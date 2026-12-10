# SCRUM-38 — ZaloPay Sandbox refund (patch for supplied checkout)

## Scope / review

The supplied archive contains the late-payment obligation (`OrderZaloPaySettlement`), `Payments`, `RefundAttempts`, and existing migrations. It does not contain the cited `docs/scrum-44-revenue-reconciliation-handoff.md`, the Jira ticket mapping for SCRUM-38, or the replacement/source snapshot implementation described in checkout contract 7.4. No original Git history, database, or User Secrets was supplied. This patch implements the gateway portion and the minimum read/approve workflow for existing obligations, not general cancellation/replacement or final Scrum approval.

- Gateway: fixed sandbox `v2/refund` and `v2/query_refund`, signed using Key1. Refund acknowledgement does not settle money. Query uses same `m_refund_id`; uncertain HTTP/NotFound keeps Pending.
- Worker: only approved ZaloPay Pending refunds; verified original receipt and source/amount guards; claim under customer/order SQL transaction before HTTP, query same ID after restart. No external HTTP in a SQL transaction. Only a terminal query result updates Payment/attempt and existing invoice in one transaction; publishes OrderChanged after commit; no wallet credit.
- Admin routes (require `order.view` AND `payment.refund`, DB authorization, order version and idempotency): GET `/api/admin/orders/{orderId}/refunds`, GET `.../{refundId}`, POST `.../{refundId}/approve`. Approval does not change financial status.
- No schema changes: reuse existing `RefundAttempts`. Guard supports late full refund and a single cancelled detail; no arbitrary multi-line partial refund without immutable source snapshot. Replacement endpoint/lineage and general cancellation are not implemented by this patch. `canReplace` is false. Unknown submission or NotFound is held for reconciliation indefinitely; intentionally no blind retry/new merchant ID. A crash just before HTTP may require manual provider reconciliation. No automatic transition from Failed. Conflicting provider IDs are audited and held Pending. Terminal contradictions require manual investigation.

Official reference: https://docs.zalopay.vn/docs/specs/order-refund/ ; https://docs.zalopay.vn/docs/specs/order-query-refund/ ; https://docs.zalopay.vn/docs/developer-tools/knowledge-base/status-codes/ .

## Setup and verification (PowerShell from repository root)

Use .NET 10 SDK and a separate SQL Server Sandbox DB. Do not use production DB or real money. Create/obtain a reachable HTTPS callback pointing to the actual API, not just the probe listener. Existing script `scripts/configure-zalopay-sandbox.ps1 -UseOfficialDemo -CallbackUrl <https URL>` can configure a published trial merchant when available. Otherwise enter the merchant's actual Sandbox values locally:

```powershell
$api = 'Backend/src/CyberManagement.API'
dotnet user-secrets set 'Payments:ZaloPaySandbox:AppId' '<sandbox app id>' --project $api
dotnet user-secrets set 'Payments:ZaloPaySandbox:Key1' '<sandbox key1>' --project $api
dotnet user-secrets set 'Payments:ZaloPaySandbox:Key2' '<sandbox key2>' --project $api
dotnet user-secrets set 'Payments:ZaloPaySandbox:CallbackUrl' 'https://<public-api-host>/api/payments/zalopay/callback' --project $api
dotnet user-secrets set 'Payments:ZaloPaySandbox:RedirectUrl' 'http://127.0.0.1:5173' --project $api
dotnet user-secrets set 'Payments:ZaloPaySandbox:Enabled' 'true' --project $api
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = 'Server=localhost;Database=CyberManagement_Sandbox;Trusted_Connection=True;TrustServerCertificate=True'
dotnet build Backend/CyberManagement.slnx
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --zalopay-gateway-checks
# Use a separate disposable SQL check connection (see Backend/README.md).
$env:AUTH_CHECKS_SQL_CONNECTION = 'Server=localhost;Database=CyberManagement_RefundChecks;Trusted_Connection=True;TrustServerCertificate=True'
dotnet run --project Backend/tests/CyberManagement.API.Checks -- --order-zalopay-only
```

Do not copy keys into source control or evidence. Ensure the SQL test connection is disposable; check fixture initialization/cleanup before executing.

For end-to-end evidence: create TopUp and successful Order sandbox payments, then simulate an expired order with late verified receipt; read refund with authorized admin JWT; approve using its `orderVersion`, a unique `Idempotency-Key`, and body `{"expectedVersion":"..."}`. Worker runs every 15s and queries a claimed attempt no sooner than 30s. Verify actual Sandbox refund success using the merchant portal and DB attempt/payment, order state and invoice net (if already issued), no wallet credit, and no duplicate refund on replay/restart. If provider does not allow this transaction or status is ambiguous, record that explicitly. SCRUM-44 still requires three real successful Sandbox transactions and owner confirmation per supplied review note.

## Verification status

In this environment `dotnet` and SQL Server are unavailable, so build, fixture execution, SQL concurrency, and live Sandbox are **NOT RUN**. New mocked HTTP protocol and SQL workflow regression cases are included, not claimed passing. Static `git diff --check` only. No credentials/DB changes/real transactions were made. This is a proposed code patch for review, not evidence of completed SCRUM-38 or SCRUM-44.
