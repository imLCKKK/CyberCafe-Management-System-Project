import React, { useEffect, useMemo, useState } from 'react';
import {
  AlertTriangle,
  CheckCircle2,
  CircleDollarSign,
  Download,
  RefreshCw,
  RotateCcw,
  Tag,
  Wallet,
} from 'lucide-react';
import { useAuth } from '../../shared/auth/AuthContext';
import { AdminPage, Notice, Panel, Row, StatCard, Status, Table } from '../shared/AdminUI';
import { DonutChart, SignedBarChart, TrendChart } from '../shared/Charts';
import {
  addDays,
  buildChartRows,
  exportRevenueCsv,
  firstDayOfMonth,
  formatReportMoney,
  formatVietnamDateTime,
  getReconciliationReport,
  getRevenueReport,
  matchesReportRange,
  methodLabel,
  paymentStatusLabel,
  sourceLabel,
  timeBasisLabel,
  transactionTypeLabel,
  validateDateRange,
  vietnamToday,
} from './reportApi';

function triggerCsvDownload(csv, filename) {
  const payload = csv.startsWith('\uFEFF') ? csv : `\uFEFF${csv}`;
  const url = URL.createObjectURL(new Blob([payload], { type: 'text/csv;charset=utf-8' }));
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = filename;
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

function formatReferenceList(references = []) {
  return references.map(ref => `${ref.entityType} #${ref.entityId}`).join(', ') || '—';
}

function formatTransactionSource(tx) {
  if (tx.orderId != null) {
    return tx.orderDetailId != null ? `Đơn #${tx.orderId} · dòng #${tx.orderDetailId}` : `Đơn #${tx.orderId}`;
  }
  if (tx.sessionChargeId != null) return `Phí phiên #${tx.sessionChargeId}`;
  return '—';
}

export function ReportsPage() {
  const { principal } = useAuth();
  const canView = principal?.type === 'employee' && principal.permissions?.includes('report.view');
  const identity = `${principal?.type ?? ''}:${principal?.employeeId ?? ''}`;

  const today = vietnamToday();
  const [range, setRange] = useState({ from: addDays(today, -6), to: today });
  const [refreshTick, setRefreshTick] = useState(0);
  const [state, setState] = useState({
    loading: true,
    requestedFrom: '',
    requestedTo: '',
    report: null,
    reconciliation: null,
    reportError: '',
    reconciliationError: '',
  });
  const [exporting, setExporting] = useState(false);
  const [actionError, setActionError] = useState('');
  const [actionNotice, setActionNotice] = useState('');

  const rangeError = validateDateRange(range);

  useEffect(() => {
    if (!canView) {
      setState({
        loading: false,
        requestedFrom: range.from,
        requestedTo: range.to,
        report: null,
        reconciliation: null,
        reportError: 'Bạn không có quyền xem báo cáo doanh thu (cần quyền report.view).',
        reconciliationError: '',
      });
      return undefined;
    }
    if (rangeError) {
      setState({
        loading: false,
        requestedFrom: range.from,
        requestedTo: range.to,
        report: null,
        reconciliation: null,
        reportError: '',
        reconciliationError: '',
      });
      return undefined;
    }

    const controller = new AbortController();
    let active = true;
    setState(current => ({
      loading: true,
      requestedFrom: range.from,
      requestedTo: range.to,
      report: matchesReportRange(current.report, range) ? current.report : null,
      reconciliation: matchesReportRange(current.reconciliation, range) ? current.reconciliation : null,
      reportError: '',
      reconciliationError: '',
    }));

    Promise.allSettled([
      getRevenueReport(range, controller.signal),
      getReconciliationReport(range, controller.signal),
    ]).then(([reportResult, reconResult]) => {
      if (!active || controller.signal.aborted) return;
      const nextReport = reportResult.status === 'fulfilled' ? reportResult.value : null;
      const nextRecon = reconResult.status === 'fulfilled' ? reconResult.value : null;
      const nextReportError = reportResult.status === 'rejected'
        ? (reportResult.reason?.message || 'Không thể tải báo cáo doanh thu từ máy chủ.')
        : '';
      const nextReconError = reconResult.status === 'rejected'
        ? (reconResult.reason?.message || 'Không thể tải dữ liệu đối soát từ máy chủ.')
        : '';
      setState({
        loading: false,
        requestedFrom: range.from,
        requestedTo: range.to,
        report: nextReport,
        reconciliation: nextRecon,
        reportError: nextReportError,
        reconciliationError: nextReconError,
      });
    });

    return () => {
      active = false;
      controller.abort();
    };
  }, [canView, identity, range.from, range.to, rangeError, refreshTick]);

  const isRangeMatched = !rangeError && state.requestedFrom === range.from && state.requestedTo === range.to;
  const report = !rangeError && matchesReportRange(state.report, range) ? state.report : null;
  const reconciliation = !rangeError && matchesReportRange(state.reconciliation, range) ? state.reconciliation : null;
  const isLoadingCurrentRange = canView && !rangeError && (state.loading || !isRangeMatched);

  async function handleExportCsv() {
    if (exporting || isLoadingCurrentRange || rangeError || !report) return;
    setExporting(true);
    setActionError('');
    setActionNotice('');
    try {
      const csv = await exportRevenueCsv(range);
      triggerCsvDownload(csv, `bao-cao-doanh-thu-${range.from}-${range.to}.csv`);
      setActionNotice(`Đã xuất báo cáo CSV giai đoạn ${range.from} → ${range.to}.`);
    } catch (error) {
      setActionError(error?.message || 'Không thể xuất file CSV từ máy chủ.');
    } finally {
      setExporting(false);
    }
  }

  const chartRows = useMemo(() => (report ? buildChartRows(report.daily) : []), [report]);
  const gamingSource = report?.sources.find(x => x.source === 'Gaming') ?? { collectedAmount: 0, refundedAmount: 0, netRevenue: 0 };
  const foodSource = report?.sources.find(x => x.source === 'Food') ?? { collectedAmount: 0, refundedAmount: 0, netRevenue: 0 };
  const hasNegativeSource = gamingSource.netRevenue < 0 || foodSource.netRevenue < 0;
  const occupancyPercent = report && report.operations.totalComputersCount > 0
    ? Math.round((report.operations.occupiedComputersCount / report.operations.totalComputersCount) * 100)
    : 0;
  const series = [
    { key: 'gaming', name: 'Tiền máy' },
    { key: 'food', name: 'Đơn món / đồ uống' },
  ];
  const activeReportError = (!canView || isRangeMatched) ? state.reportError : '';
  const activeReconciliationError = (!canView || isRangeMatched) ? state.reconciliationError : '';
  const combinedError = rangeError || actionError || activeReportError || activeReconciliationError;

  const breakdownRows = report ? [
    ...report.sources.map(row => ({
      id: `source-${row.source}`,
      group: 'Nguồn dịch vụ',
      name: sourceLabel(row.source),
      collected: row.collectedAmount,
      refunded: row.refundedAmount,
      net: row.netRevenue,
    })),
    ...report.paymentMethods.map(row => ({
      id: `method-${row.method}`,
      group: 'Phương thức',
      name: methodLabel(row.method),
      collected: row.collectedAmount,
      refunded: row.refundedAmount,
      net: row.netRevenue,
    })),
  ] : [];

  return (
    <AdminPage
      live
      title="Báo cáo & thống kê"
      description="Doanh thu dịch vụ, giảm giá voucher, hoàn tiền, dòng tiền nạp ví tách riêng và đối soát giao dịch từ SQL."
      actions={
        <div className="admin-actions">
          <button
            type="button"
            className="cafe-button"
            disabled={isLoadingCurrentRange || !canView || Boolean(rangeError)}
            onClick={() => {
              setActionError('');
              setActionNotice('');
              setRefreshTick(value => value + 1);
            }}
          >
            <RefreshCw size={15} /> {isLoadingCurrentRange ? 'Đang tải…' : 'Làm mới'}
          </button>
          <button
            type="button"
            className="cafe-button primary"
            disabled={isLoadingCurrentRange || exporting || !canView || Boolean(rangeError) || !report}
            onClick={handleExportCsv}
          >
            <Download size={15} /> {exporting ? 'Đang xuất…' : 'Xuất CSV'}
          </button>
        </div>
      }
    >
      <Notice
        error={combinedError}
        notice={actionNotice}
        clear={() => {
          setActionError('');
          setActionNotice('');
        }}
      />

      <div className="admin-date-filter">
        <label>
          Từ ngày
          <input
            type="date"
            value={range.from}
            onChange={event => setRange({ ...range, from: event.target.value })}
          />
        </label>
        <label>
          Đến ngày
          <input
            type="date"
            value={range.to}
            onChange={event => setRange({ ...range, to: event.target.value })}
          />
        </label>
        <button type="button" className="cafe-button" onClick={() => setRange({ from: today, to: today })}>
          Hôm nay
        </button>
        <button type="button" className="cafe-button" onClick={() => setRange({ from: addDays(today, -6), to: today })}>
          7 ngày
        </button>
        <button type="button" className="cafe-button" onClick={() => setRange({ from: addDays(today, -29), to: today })}>
          30 ngày
        </button>
        <button type="button" className="cafe-button" onClick={() => setRange({ from: firstDayOfMonth(today), to: today })}>
          Tháng này
        </button>
      </div>

      {isLoadingCurrentRange && !report && !reconciliation && (
        <div className="admin-report-loading" role="status" aria-live="polite">
          {`Đang tải số liệu báo cáo và đối soát giai đoạn ${range.from} → ${range.to} từ máy chủ…`}
        </div>
      )}

      {report && (
        <>
          <div className="cafe-stats">
            <StatCard label="Doanh thu dịch vụ (ròng)" value={formatReportMoney(report.netRevenue)} icon={CircleDollarSign}>
              <span>Thu gộp {formatReportMoney(report.collectedAmount)} − Hoàn {formatReportMoney(report.refundedAmount)}</span>
            </StatCard>
            <StatCard label="Giảm giá voucher" value={formatReportMoney(report.discountAmount)} icon={Tag}>
              <span>Tách riêng trên đơn món hợp lệ (không trừ lần hai)</span>
            </StatCard>
            <StatCard label="Đã hoàn tiền trong kỳ" value={formatReportMoney(report.refundedAmount)} icon={RotateCcw}>
              <span>Hoàn ví / ZaloPay đã xác nhận</span>
            </StatCard>
            <StatCard label="Nạp ví thực nhận (không tính doanh thu)" value={formatReportMoney(report.topUpCollectedAmount)} icon={Wallet}>
              <span>
                Quầy {formatReportMoney(report.topUpBreakdown.counterCashCollectedAmount)} · ZaloPay {formatReportMoney(report.topUpBreakdown.zaloPayCollectedAmount)}
              </span>
            </StatCard>
          </div>

          <div className="admin-grid-two">
            <Panel
              title="Xu hướng doanh thu"
              description="Ghi nhận theo ngày giao dịch ở múi giờ Việt Nam (UTC+07:00), gồm cả ngày không phát sinh."
            >
              <TrendChart data={chartRows} series={series} />
            </Panel>
            <Panel
              title="Cơ cấu doanh thu dịch vụ"
              description={hasNegativeSource
                ? 'Kỳ đang có nguồn thu ròng âm do khoản hoàn; hiển thị biểu đồ cột trục 0 với giá trị có dấu khớp bảng & CSV.'
                : 'Tách Tiền máy và Đơn món từ cùng số liệu API; không bao gồm tiền nạp ví.'}
            >
              {hasNegativeSource ? (
                <SignedBarChart
                  label="Doanh thu ròng"
                  currency
                  formatValue={formatReportMoney}
                  data={[
                    { name: 'Tiền máy', value: gamingSource.netRevenue },
                    { name: 'Đơn món', value: foodSource.netRevenue },
                  ]}
                />
              ) : (
                <DonutChart
                  label="doanh thu"
                  currency
                  data={[
                    { name: 'Tiền máy', value: gamingSource.netRevenue },
                    { name: 'Đơn món', value: foodSource.netRevenue },
                  ]}
                />
              )}
              {hasNegativeSource && (
                <p className="admin-report-explanation">
                  Một nguồn thu đang âm trong kỳ do khoản hoàn phát sinh từ giao dịch kỳ trước; biểu đồ cột giữ nguyên giá trị có dấu khớp bảng chi tiết và CSV.
                </p>
              )}
            </Panel>
          </div>

          <div className="admin-grid-two admin-grid-equal">
            <Panel
              title="Thu & hoàn theo nguồn và phương thức"
              description="Chuẩn hóa một nguồn tiền duy nhất: ví lấy từ ledger, tiền mặt và ZaloPay lấy từ Payments Succeeded."
            >
              <Table
                rows={breakdownRows}
                pageSize={10}
                resetKey={`${report.from}-${report.to}`}
                columns={[
                  { key: 'group', label: 'Nhóm' },
                  { key: 'name', label: 'Khoản mục' },
                  { key: 'collected', label: 'Thu gộp', render: row => formatReportMoney(row.collected) },
                  { key: 'refunded', label: 'Đã hoàn', render: row => formatReportMoney(row.refunded) },
                  { key: 'net', label: 'Thu ròng', render: row => <strong>{formatReportMoney(row.net)}</strong> },
                ]}
              />
            </Panel>

            <Panel
              title="Đối chiếu dòng tiền, nạp ví & kho"
              description="Các khoản dưới đây tách khỏi doanh thu dịch vụ để đối chiếu tiền thực nhận và biến động kho."
            >
              <div className="admin-report-explanation">
                <Row label="Nạp ví tại quầy (tiền mặt thực nhận)">{formatReportMoney(report.topUpBreakdown.counterCashCollectedAmount)}</Row>
                <Row label="Tiền tặng khuyến mãi nạp quầy (chỉ đối chiếu ledger)">{formatReportMoney(report.topUpBreakdown.counterBonusAmount)}</Row>
                <Row label="Nạp ví qua ZaloPay">{formatReportMoney(report.topUpBreakdown.zaloPayCollectedAmount)}</Row>
                <Row label="Đơn món tiền mặt chờ thu (hiện tại)">{formatReportMoney(report.operations.pendingCashAmount)}</Row>
                <Row label="Phiếu nhập kho trong kỳ">{formatReportMoney(report.operations.stockReceiptTotalAmount)}</Row>
                <Row label="Biến động kho trong kỳ">
                  {`Nhập +${report.operations.stockReceiveUnits} · Bán -${report.operations.stockSaleUnits} · Hoàn tồn +${report.operations.stockReturnUnits} · Điều chỉnh ${report.operations.stockAdjustNetUnits >= 0 ? `+${report.operations.stockAdjustNetUnits}` : report.operations.stockAdjustNetUnits}`}
                </Row>
                <Row label="Phiên bắt đầu trong kỳ / Công suất máy">
                  {`${report.operations.sessionsStartedCount} phiên · ${report.operations.occupiedComputersCount}/${report.operations.totalComputersCount} máy (${occupancyPercent}%)`}
                </Row>
                <p>
                  Nạp ví là tiền ứng trước, không phải doanh thu dịch vụ; tiền tặng nạp quầy chỉ ghi có ví và không cộng vào tiền thực nhận.
                  Hoàn tiền trừ vào doanh thu tại ngày hoàn. Giá trị phiếu nhập kho không phải giá vốn tiêu thụ.
                </p>
              </div>
            </Panel>
          </div>

          <Panel
            title="Sản phẩm bán chạy"
            description="Tổng hợp từ snapshot lúc đặt của các dòng món còn hiệu lực thuộc đơn đã thanh toán (hoặc đơn 0đ voucher 100%) trong kỳ."
          >
            <Table
              rows={report.topProducts}
              idKey="productId"
              pageSize={8}
              resetKey={`${report.from}-${report.to}`}
              empty="Chưa có món bán ra trong khoảng ngày đã chọn."
              columns={[
                { key: 'productName', label: 'Sản phẩm' },
                { key: 'quantity', label: 'Số phần', sortValue: row => row.quantity },
                { key: 'grossAmount', label: 'Giá trị gốc', sortValue: row => row.grossAmount, render: row => formatReportMoney(row.grossAmount) },
                { key: 'discountAmount', label: 'Giảm voucher', sortValue: row => row.discountAmount, render: row => formatReportMoney(row.discountAmount) },
                { key: 'netAmount', label: 'Sau giảm', sortValue: row => row.netAmount, render: row => <strong>{formatReportMoney(row.netAmount)}</strong> },
              ]}
            />
          </Panel>

          <Panel
            title="Chi tiết theo ngày"
            description={`${report.from} → ${report.to} · Bao gồm hai ngày đầu/cuối theo UTC+07:00, tối đa 366 ngày. Dùng chung số liệu với biểu đồ và file CSV.`}
          >
            <Table
              rows={chartRows}
              pageSize={10}
              resetKey={`${report.from}-${report.to}`}
              columns={[
                { key: 'day', label: 'Ngày', sortValue: row => row.day },
                { key: 'gaming', label: 'Tiền máy', sortValue: row => row.gaming, render: row => formatReportMoney(row.gaming) },
                { key: 'food', label: 'Đơn món sau hoàn', sortValue: row => row.food, render: row => formatReportMoney(row.food) },
                { key: 'collected', label: 'Thu gộp', sortValue: row => row.collected, render: row => formatReportMoney(row.collected) },
                { key: 'discount', label: 'Giảm voucher', sortValue: row => row.discount, render: row => formatReportMoney(row.discount) },
                { key: 'refunded', label: 'Hoàn tiền', sortValue: row => row.refunded, render: row => formatReportMoney(row.refunded) },
                { key: 'total', label: 'Doanh thu ròng', sortValue: row => row.total, render: row => <strong>{formatReportMoney(row.total)}</strong> },
                { key: 'topUp', label: 'Nạp ví (tách riêng)', sortValue: row => row.topUp, render: row => formatReportMoney(row.topUp) },
              ]}
            />
          </Panel>
        </>
      )}

      {reconciliation && (
        <Panel
          title="Đối soát nguồn số liệu & giao dịch"
          description="Kiểm tra chéo đơn hàng, phí phiên, kho, lượt voucher, ledger ví, Payment và hóa đơn (chỉ đọc, không tự sửa dữ liệu)."
          actions={
            <Status value={reconciliation.isBalanced ? 'Completed' : 'Pending'}>
              {reconciliation.isBalanced
                ? 'Cân bằng · 0 sai lệch'
                : `Phát hiện ${reconciliation.issueCount} sai lệch`}
            </Status>
          }
        >
          <div className="admin-report-explanation">
            <div className="admin-reconciliation-meta">
              <span className="admin-reconciliation-chip">
                {reconciliation.isBalanced ? <CheckCircle2 size={15} /> : <AlertTriangle size={15} />}
                {`Đã kiểm tra: ${reconciliation.checkedOrders} đơn · ${reconciliation.checkedSessionCharges} khoản phí phiên · ${reconciliation.checkedInvoices} hóa đơn`}
              </span>
              {reconciliation.confirmationSummary.transactionCount > 0 && (
                <span className="admin-reconciliation-chip warning">
                  {`ZaloPay ghi nhận theo giờ xác nhận hệ thống: ${reconciliation.confirmationSummary.transactionCount} giao dịch (Thu ${formatReportMoney(reconciliation.confirmationSummary.collectedAmount)} · Hoàn ${formatReportMoney(reconciliation.confirmationSummary.refundedAmount)})`}
                </span>
              )}
            </div>

            {reconciliation.issues.length > 0 && (
              <div className="admin-reconciliation-block">
                <h3>Danh sách sai lệch cần xử lý</h3>
                <Table
                  rows={reconciliation.issues.map((issue, index) => ({
                    ...issue,
                    id: `${issue.code}-${index}`,
                  }))}
                  pageSize={8}
                  resetKey={`${reconciliation.from}-${reconciliation.to}-issues`}
                  columns={[
                    { key: 'code', label: 'Mã lỗi', render: row => <code>{row.code}</code> },
                    { key: 'message', label: 'Mô tả' },
                    { key: 'expectedValue', label: 'Kỳ vọng', render: row => row.expectedValue != null ? `${new Intl.NumberFormat('vi-VN').format(row.expectedValue)} ${row.unit || ''}`.trim() : '—' },
                    { key: 'actualValue', label: 'Thực tế', render: row => row.actualValue != null ? `${new Intl.NumberFormat('vi-VN').format(row.actualValue)} ${row.unit || ''}`.trim() : '—' },
                    { key: 'references', label: 'Tham chiếu', render: row => formatReferenceList(row.references) },
                  ]}
                />
              </div>
            )}

            <details className="admin-chart-data">
              <summary>{`Xem bảng truy vết giao dịch (${reconciliation.transactions.length} dòng liên quan)`}</summary>
              <Table
                rows={reconciliation.transactions.map(tx => ({
                  ...tx,
                  id: `${tx.entityType}-${tx.entityId}`,
                }))}
                pageSize={10}
                resetKey={`${reconciliation.from}-${reconciliation.to}-tx`}
                empty="Chưa có giao dịch liên quan trong khoảng ngày đã chọn."
                columns={[
                  { key: 'entity', label: 'Bản ghi', render: row => `${row.entityType} #${row.entityId}` },
                  { key: 'source', label: 'Nguồn', render: row => formatTransactionSource(row) },
                  { key: 'type', label: 'Loại', render: row => transactionTypeLabel(row.type) },
                  { key: 'method', label: 'Phương thức', render: row => methodLabel(row.method) },
                  { key: 'status', label: 'Trạng thái', render: row => paymentStatusLabel(row.status) },
                  { key: 'amount', label: 'Số tiền', sortValue: row => row.amount, render: row => <strong>{formatReportMoney(row.amount)}</strong> },
                  { key: 'paymentTime', label: 'Mốc ghi nhận', render: row => formatVietnamDateTime(row.paymentTime) },
                  { key: 'paymentTimeBasis', label: 'Căn cứ thời gian', render: row => timeBasisLabel(row.paymentTimeBasis) },
                ]}
              />
            </details>
          </div>
        </Panel>
      )}
    </AdminPage>
  );
}
