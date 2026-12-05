import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Banknote, CheckCircle2, Clock3, RefreshCw, ShoppingBag } from 'lucide-react';
import { AdminPage, StatCard, Panel, Table, Toolbar, Filter, Status, Notice, DetailDialog, Row, ExportButton } from '../shared/AdminUI';
import { useAuth } from '../../shared/auth/AuthContext';
import { useRealtime } from '../../shared/realtime/useRealtime';
import {
  ADMIN_ORDER_FILTERS, cancelOrder, cancellationStatusLabel, collectCashForOrder, confirmOrderItem,
  fetchAdminOrder, fetchAdminOrders, orderCanCancel, orderCanCollectCash, orderCanConfirmItems,
  orderDate, orderItemStatusLabel, orderMoney, orderPaymentMethodLabel, orderPaymentStatusLabel,
  orderStatusLabel, rejectOrderCancellation,
} from '../../shared/orders/orderApi.js';

const events = ['OrderChanged'];
const empty = { items: [], totalCount: 0, page: 1, pageSize: 20, loading: true, error: null };

export function OrdersPage() {
  const [params] = useSearchParams();
  const { principal, accessToken } = useAuth();
  const [state, setState] = useState(empty);
  const [page, setPage] = useState(1);
  const [status, setStatus] = useState('all');
  const [query, setQuery] = useState('');
  const [selectedId, setSelectedId] = useState(Number(params.get('order')) || null);
  const [detail, setDetail] = useState({ loading: false, order: null, error: null });
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [cancelReason, setCancelReason] = useState('');
  const [rejectReason, setRejectReason] = useState('');
  const [revision, setRevision] = useState(0);
  const guard = useRef(false);
  const canView = principal?.type === 'employee' && principal.permissions.includes('order.view');
  const canUpdate = principal?.type === 'employee' && principal.permissions.includes('order.status.update');
  const canCollect = principal?.type === 'employee' && principal.permissions.includes('payment.create');
  const canCancel = principal?.type === 'employee' && principal.permissions.includes('order.cancel');

  const reload = useCallback(() => setRevision(value => value + 1), []);

  useEffect(() => {
    if (!canView) { setState({ ...empty, loading: false }); return undefined; }
    const controller = new AbortController();
    let current = true;
    setState(previous => ({ ...previous, loading: true, error: null }));
    fetchAdminOrders({ page, pageSize: 20, status: status === 'all' ? undefined : status, signal: controller.signal })
      .then(result => { if (current) setState({ items: result.items, totalCount: result.totalCount, page: result.page, pageSize: result.pageSize, loading: false, error: null }); })
      .catch(failure => { if (current && failure.name !== 'AbortError') setState({ ...empty, loading: false, error: failure }); });
    return () => { current = false; controller.abort(); };
  }, [canView, page, status, revision]);

  useEffect(() => {
    if (!selectedId) { setDetail({ loading: false, order: null, error: null }); return undefined; }
    const controller = new AbortController();
    let current = true;
    setDetail({ loading: true, order: null, error: null });
    fetchAdminOrder(selectedId, { signal: controller.signal })
      .then(order => { if (current) setDetail({ loading: false, order, error: null }); })
      .catch(failure => { if (current && failure.name !== 'AbortError') setDetail({ loading: false, order: null, error: failure }); });
    return () => { current = false; controller.abort(); };
  }, [selectedId, revision]);

  useRealtime({
    enabled: canView, accessToken, events,
    onEvent: reload, onReady: reload,
  });

  const rows = useMemo(() => state.items.filter(order => {
    if (status !== 'all' && order.status !== status) return false;
    const needle = query.trim().toLocaleLowerCase('vi');
    if (!needle) return true;
    return `${order.id} ${order.customerId} ${order.items.map(item => item.productNameSnapshot).join(' ')}`
      .toLocaleLowerCase('vi').includes(needle);
  }), [state.items, status, query]);

  const pendingItems = rows.reduce((sum, order) => sum + order.items.filter(item => item.status === 'Pending').length, 0);
  const confirmedItems = rows.reduce((sum, order) => sum + order.items.filter(item => item.status === 'Confirmed').length, 0);
  const awaitingCash = rows.filter(order => orderCanCollectCash(order)).length;
  const pages = Math.max(1, Math.ceil(state.totalCount / 20));

  async function run(action, successMessage) {
    if (guard.current) return null;
    guard.current = true; setBusy(true); setError(''); setNotice('');
    try {
      const result = await action();
      setNotice(successMessage);
      reload();
      return result;
    } catch (failure) {
      setError(failure.status === 409
        ? `${failure.message} Đơn vừa thay đổi; danh sách đã được tải lại.`
        : failure.message);
      reload();
      return null;
    } finally {
      guard.current = false; setBusy(false);
    }
  }

  const order = detail.order;
  return <AdminPage title="Quản lý gọi món" description="Xác nhận món, thu tiền mặt và theo dõi thanh toán của khách." live
    actions={<button className="cafe-button" disabled={state.loading} onClick={reload}><RefreshCw size={16}/>Tải lại</button>}>
    <Notice notice={notice} error={error} clear={() => { setNotice(''); setError(''); }}/>
    {!canView ? <div className="cafe-error" role="alert">Bạn không có quyền xem đơn món.</div> : <>
      <div className="cafe-stats">
        <StatCard label="Tổng đơn món" value={state.totalCount} icon={ShoppingBag}/>
        <StatCard label="Món đang chờ" value={pendingItems} icon={Clock3}/>
        <StatCard label="Món đã xác nhận" value={confirmedItems} icon={CheckCircle2}/>
        <StatCard label="Đơn chờ thu tiền mặt" value={awaitingCash} icon={Banknote}/>
      </div>
      <Panel title="Danh sách đơn món" description="Giá và số lượng theo thời điểm khách đặt món." actions={<ExportButton filename="don-mon.csv" headers={['Mã', 'Khách', 'Thời gian', 'Còn phải thu', 'Trạng thái']} rows={rows.map(row => [row.id, `KH${row.customerId}`, orderDate(row.createdAtUtc), row.payment.outstandingAmount, orderStatusLabel(row.status)])} onError={setError}/>}>
        <Toolbar query={query} onQuery={setQuery} placeholder="Tìm mã đơn, mã khách, tên món…" onReset={() => { setQuery(''); setStatus('all'); setPage(1); }}>
          <Filter label="Trạng thái đơn" value={status} onChange={value => { setStatus(value); setPage(1); }} options={[['all', 'Tất cả trạng thái'], ...ADMIN_ORDER_FILTERS.map(value => [value, orderStatusLabel(value)])]}/>
        </Toolbar>
        {state.loading ? <p role="status">Đang tải đơn món…</p>
          : state.error ? <div className="cafe-error" role="alert">{state.error.message}</div>
            : <Table rows={rows} resetKey={`${query}${status}`} columns={[
              { key: 'id', label: 'Đơn / Khách', render: row => <><button className="admin-link" onClick={() => setSelectedId(row.id)}>#{row.id}</button><small>KH{row.customerId}{row.gamingSessionId ? ` · Phiên #${row.gamingSessionId}` : ''}</small></> },
              { key: 'items', label: 'Món đã đặt', render: row => <>{row.items.slice(0, 2).map(item => <small key={item.id}>{item.quantity} × {item.productNameSnapshot}</small>)}{row.items.length > 2 && <small>+{row.items.length - 2} món khác</small>}</> },
              { key: 'time', label: 'Thời gian', render: row => orderDate(row.createdAtUtc) },
              { key: 'amount', label: 'Tổng tiền', sortValue: row => row.payableAmount, render: row => <>{orderMoney(row.payableAmount)}<small>{orderPaymentMethodLabel(row.payment.method)} · {orderPaymentStatusLabel(row.payment.paymentStatus)}</small></> },
              { key: 'status', label: 'Trạng thái', render: row => <Status value={row.status}>{orderStatusLabel(row.status)}</Status> },
              { key: 'action', label: '', render: row => <button className="cafe-button" onClick={() => setSelectedId(row.id)}>Xử lý đơn</button> },
            ]}/>}
        <nav className="admin-pagination" aria-label="Trang đơn món">
          <span>{state.totalCount ? `${(state.page - 1) * state.pageSize + 1}–${Math.min(state.page * state.pageSize, state.totalCount)}` : '0'} / {state.totalCount} bản ghi</span>
          <div><button className="cafe-icon-button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Trang trước</button><span>{page} / {pages}</span><button className="cafe-icon-button" disabled={page >= pages} onClick={() => setPage(page + 1)}>Trang sau</button></div>
        </nav>
      </Panel>
    </>}
    {selectedId && <DetailDialog title={order ? `Xử lý đơn #${order.id}` : `Xử lý đơn #${selectedId}`} onClose={() => setSelectedId(null)}>
      {detail.loading && <p role="status">Đang tải chi tiết đơn…</p>}
      {detail.error && <div className="cafe-error" role="alert">{detail.error.message}</div>}
      {order && <>
        <Row label="Khách hàng">KH{order.customerId}</Row>
        <Row label="Thời gian đặt">{orderDate(order.createdAtUtc)}</Row>
        <Row label="Thanh toán">{orderPaymentMethodLabel(order.payment.method)} · {orderPaymentStatusLabel(order.payment.paymentStatus)}</Row>
        <Row label="Còn phải thu">{orderMoney(order.payment.outstandingAmount)}</Row>
        {order.voucher && <Row label="Voucher">{order.voucher.code} (−{orderMoney(order.voucher.discountAmount)})</Row>}
        {order.items.map(item => <div className="admin-detail-line" key={item.id}>
          <div><strong>{item.quantity} × {item.productNameSnapshot}</strong><small>{orderMoney(item.unitPrice)} / phần · {orderMoney(item.netAmount)}</small><Status value={item.status}>{orderItemStatusLabel(item.status)}</Status></div>
          <div className="admin-actions">
            {canUpdate && item.status === 'Pending' && orderCanConfirmItems(order) && <button className="cafe-button primary" disabled={busy} onClick={() => run(() => confirmOrderItem(order.id, item.id, { expectedVersion: order.version }), `Đã xác nhận món ${item.productNameSnapshot}.`)}>Xác nhận món</button>}
            {canUpdate && item.status === 'Pending' && !orderCanConfirmItems(order) && <small className="admin-low-stock">Chưa đủ điều kiện nhận món. {order.payment.paymentStatus === 'PendingCollection' ? 'Cần thu tiền mặt trước.' : 'Máy chủ chưa xác minh thanh toán.'}</small>}
          </div>
        </div>)}
        {canCancel && order.cancellationRequests?.length > 0 && <div className="admin-cancel-requests">
          <h3>Yêu cầu hủy của khách</h3>
          {order.cancellationRequests.map(request => <div className="admin-cancel-request" key={request.id}>
            <div>
              <Status value={request.status}>{cancellationStatusLabel(request.status)}</Status>
              <small>{request.reason}</small>
              {request.resolutionReason && <small>Phản hồi: {request.resolutionReason}</small>}
            </div>
            {request.status === 'Pending' && canCancel && <div className="admin-actions">
              <label className="admin-cancel-field">
                <span>Lý do từ chối</span>
                <input value={rejectReason} maxLength={250} placeholder="Bắt buộc khi từ chối" onChange={event => setRejectReason(event.target.value)}/>
              </label>
              <button className="cafe-button" disabled={busy || !rejectReason.trim()} onClick={() => run(() => rejectOrderCancellation(order.id, request.id, { reason: rejectReason.trim(), expectedVersion: order.version }), 'Đã từ chối yêu cầu hủy.')}>Từ chối</button>
              <button className="cafe-button primary" disabled={busy} onClick={() => run(() => cancelOrder(order.id, { reason: request.reason, expectedVersion: order.version, cancellationRequestId: request.id }), 'Đã duyệt hủy và hoàn tiền/tồn theo chính sách.')}>Duyệt hủy</button>
            </div>}
          </div>)}
        </div>}
        {canCancel && orderCanCancel(order) && <div className="admin-cancel-direct">
          <label className="admin-cancel-field">
            <span>Lý do hủy tại quầy</span>
            <input value={cancelReason} maxLength={250} placeholder="Bắt buộc khi hủy trực tiếp" onChange={event => setCancelReason(event.target.value)}/>
          </label>
          <button className="cafe-button" disabled={busy || !cancelReason.trim()} onClick={() => run(() => cancelOrder(order.id, { reason: cancelReason.trim(), expectedVersion: order.version }), 'Đã hủy đơn và hoàn tiền/tồn theo chính sách.')}>Hủy trực tiếp</button>
        </div>}
        {canCollect && orderCanCollectCash(order) && <div className="cafe-dialog-actions">
          <span>Chờ thu {orderMoney(order.payment.outstandingAmount)}</span>
          <button className="cafe-button primary" disabled={busy} onClick={() => run(() => collectCashForOrder(order.id, { expectedVersion: order.version, cashReceived: true }), `Đã ghi nhận thu tiền mặt ${orderMoney(order.payment.outstandingAmount)}.`)}>Thu tiền mặt</button>
        </div>}
        {order.payment.requiresReconciliation && <p className="cafe-error" role="alert">Khoản thanh toán đang cần đối soát. Không thu tiền lần hai và không tạo đơn thay thế.</p>}
      </>}
    </DetailDialog>}
  </AdminPage>;
}
