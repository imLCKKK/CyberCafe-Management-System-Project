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
    SELECT COUNT(*) AS EntryCount, SUM(entry.Amount) AS CreditVnd
    FROM WalletTransactions entry
    WHERE i.Purpose = 'TopUp' AND entry.CustomerId = i.CustomerId
      AND entry.SourceType = 'ZaloPayTopUp' AND entry.SourceId = CONVERT(varchar(20), i.IntentId)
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
        ConvertTo-Json -Depth 4
} finally { $sql.Dispose() }
