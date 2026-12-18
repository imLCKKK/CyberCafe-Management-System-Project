param(
    [string]$SqlConnection = 'Server=127.0.0.1\SQLEXPRESS;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=10'
)
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$statePath = Join-Path $workspace '.tools/integration-sandbox/state.json'
$state = Get-Content -Raw -LiteralPath $statePath | ConvertFrom-Json
if (!$state.initialized -or $state.workspace -ne $workspace -or
    $state.database -notmatch '^CyberManagement_ZaloPayIntegration_[a-f0-9]{32}$' -or [int]$state.customerId -le 0) {
    throw 'The retained Sandbox database does not belong to this checkout.'
}

$settings = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($SqlConnection)
$settings['Initial Catalog'] = $state.database
$sql = [System.Data.SqlClient.SqlConnection]::new($settings.ConnectionString)
try {
    $sql.Open()
    $command = $sql.CreateCommand()
    [void]$command.Parameters.Add('@customerId', [Data.SqlDbType]::Int)
    $command.Parameters['@customerId'].Value = [int]$state.customerId
    $command.CommandText = @'
SET NOCOUNT ON;
SELECT i.IntentId AS intentId, i.Purpose AS purpose, i.Status AS gatewayStatus,
       i.ExpectedAmountVnd AS expectedVnd, i.ProviderAmountVnd AS verifiedVnd,
       i.VerifiedAtUtc AS verifiedAtUtc, i.AppliedAtUtc AS appliedAtUtc,
       i.LastQueryAtUtc AS lastQueryAtUtc, i.NextQueryAtUtc AS nextQueryAtUtc,
       i.RequiresReconciliation AS requiresReconciliation, i.FailureReason AS failureReason,
       i.SettlementFailureReason AS settlementFailureReason, i.ExpiresAtUtc AS expiresAtUtc,
       c.WalletBalance AS currentWalletBalanceVnd,
       (SELECT COUNT(*) FROM WalletTransactions t WHERE t.CustomerId = c.CustomerId) AS walletLedgerCount,
       ISNULL((SELECT SUM(t.Amount) FROM WalletTransactions t WHERE t.CustomerId = c.CustomerId), 0) AS walletLedgerNetVnd,
       CASE WHEN i.Purpose = 'TopUp' THEN w.EntryCount END AS topUpLedgerCount,
       w.CreditVnd AS topUpCreditVnd, ledger.TransactionId AS walletTransactionId,
       ledger.BalanceAfter AS balanceAfterCreditVnd,
       o.OrderId AS orderId, o.Status AS orderStatus, o.TotalAmount AS orderAmountVnd,
       p.PaymentId AS paymentId, p.Status AS paymentStatus, p.Amount AS paymentVnd,
       CASE WHEN p.GatewayTransactionId IS NOT NULL AND i.ProviderTransactionId IS NOT NULL
            THEN CONVERT(bit, CASE WHEN p.GatewayTransactionId COLLATE Latin1_General_100_BIN2
                = i.ProviderTransactionId COLLATE Latin1_General_100_BIN2 THEN 1 ELSE 0 END)
       END AS providerReferenceMatchesPayment,
       issue.InvoiceId AS invoiceId, issue.Status AS invoiceStatus,
       issue.TotalAmount AS invoiceGrossVnd,
       CASE WHEN issue.InvoiceId IS NOT NULL THEN ISNULL(invoiceLines.CancelledVnd, 0) END AS invoiceCancelledVnd,
       CASE WHEN issue.InvoiceId IS NOT NULL THEN ISNULL(invoiceMoney.CollectedVnd, 0) END AS invoiceCollectedVnd,
       CASE WHEN issue.InvoiceId IS NOT NULL THEN ISNULL(invoiceMoney.RefundedVnd, 0) END AS invoiceRefundedVnd,
       CASE WHEN issue.InvoiceId IS NOT NULL THEN ISNULL(invoiceMoney.CollectedVnd, 0) - ISNULL(invoiceMoney.RefundedVnd, 0) END AS invoiceNetPaidVnd,
       JSON_QUERY((SELECT r.PaymentId AS refundPaymentId, r.RefundOfPaymentId AS originalPaymentId,
            r.InvoiceId AS invoiceId, r.Amount AS amountVnd, r.Status AS status,
            CONVERT(bit, CASE WHEN r.ApprovedAtUtc IS NOT NULL AND r.ApprovedByEmployeeId IS NOT NULL THEN 1 ELSE 0 END) AS approved,
            r.ConfirmedAt AS confirmedAtUtc, r.ReplacementOfRefundId AS replacementOfRefundId,
            JSON_QUERY(r.RefundSourceSnapshot) AS sourceItems,
            CONVERT(bit, CASE WHEN r.WalletTransactionId IS NULL THEN 1 ELSE 0 END) AS noWalletCredit,
            JSON_QUERY((SELECT a.RefundAttemptId AS attemptId, a.Status AS status,
                a.LastApi AS lastApi, a.LastReturnCode AS returnCode, a.LastSubReturnCode AS subReturnCode,
                a.CreatedAt AS createdAtUtc, a.LastQueriedAt AS lastQueriedAtUtc,
                CONVERT(bit, CASE WHEN a.GatewayRefundId IS NOT NULL AND a.GatewayRefundId = r.GatewayTransactionId THEN 1 ELSE 0 END) AS providerRefundMatchesPayment
                FROM RefundAttempts a WHERE a.PaymentId = r.PaymentId
                ORDER BY a.RefundAttemptId FOR JSON PATH, INCLUDE_NULL_VALUES)) AS attempts
            FROM Payments r WHERE r.RefundOfPaymentId = p.PaymentId AND r.Type = 'Refund' AND r.Method = 'ZaloPay'
            ORDER BY r.PaymentId FOR JSON PATH, INCLUDE_NULL_VALUES)) AS refundPayments,
       ISNULL(refunds.PendingVnd, 0) AS pendingRefundVnd,
       ISNULL(refunds.SucceededVnd, 0) AS succeededRefundVnd,
       CASE WHEN o.OrderId IS NOT NULL THEN
            (SELECT COUNT(*) FROM InventoryTransactions movement
             WHERE movement.OrderId = o.OrderId AND movement.Type = 'Return')
       END AS stockReturns
FROM ZaloPayIntents i
JOIN Customers c ON c.CustomerId = i.CustomerId
LEFT JOIN WalletTransactions ledger ON ledger.TransactionId = i.WalletTransactionId
LEFT JOIN Orders o ON o.OrderId = i.OrderId
LEFT JOIN Payments p ON p.ZaloPayIntentId = i.IntentId AND p.Type = 'Payment'
LEFT JOIN InvoiceOrders receipt ON receipt.OrderId = o.OrderId
LEFT JOIN Invoices issue ON issue.InvoiceId = receipt.InvoiceId
OUTER APPLY (
    SELECT SUM(line.CancelledAmount) AS CancelledVnd FROM InvoiceDetails line WHERE line.InvoiceId = issue.InvoiceId
) invoiceLines
OUTER APPLY (
    SELECT SUM(CASE WHEN pay.Type = 'Payment' AND pay.Status = 'Succeeded' THEN pay.Amount ELSE 0 END) AS CollectedVnd,
           SUM(CASE WHEN pay.Type = 'Refund' AND pay.Status = 'Succeeded' THEN pay.Amount ELSE 0 END) AS RefundedVnd
    FROM Payments pay WHERE pay.InvoiceId = issue.InvoiceId
) invoiceMoney
OUTER APPLY (
    SELECT COUNT(*) AS EntryCount, SUM(entry.Amount) AS CreditVnd
    FROM WalletTransactions entry
    WHERE i.Purpose = 'TopUp' AND entry.CustomerId = i.CustomerId
      AND entry.SourceType = 'ZaloPayTopUp'
      AND entry.SourceId COLLATE Latin1_General_100_BIN2 = i.MerchantTransactionId COLLATE Latin1_General_100_BIN2
) w
OUTER APPLY (
    SELECT SUM(CASE WHEN r.Status = 'Pending' THEN r.Amount ELSE 0 END) AS PendingVnd,
           SUM(CASE WHEN r.Status = 'Succeeded' THEN r.Amount ELSE 0 END) AS SucceededVnd
    FROM Payments r WHERE r.RefundOfPaymentId = p.PaymentId AND r.Type = 'Refund' AND r.Method = 'ZaloPay'
) refunds
WHERE i.CustomerId = @customerId
ORDER BY i.IntentId
FOR JSON PATH, INCLUDE_NULL_VALUES;
'@
    $output = New-Object System.Text.StringBuilder
    $rows = $command.ExecuteReader()
    try {
        while ($rows.Read()) { [void]$output.Append($rows.GetString(0)) }
    } finally { $rows.Dispose() }
    $snapshot = if ($output.Length) { $output.ToString() | ConvertFrom-Json }
    [pscustomobject]@{ observedAtUtc = [DateTimeOffset]::UtcNow.ToString('O'); intents = @($snapshot | Where-Object { $null -ne $_ }) } |
        ConvertTo-Json -Depth 12
} finally { $sql.Dispose() }
