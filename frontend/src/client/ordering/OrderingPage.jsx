import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { useLocation, useNavigate } from 'react-router-dom';
import { CheckCircle2, ChevronRight, Dices, History, Plus, RefreshCw, Search, ShoppingBag, Trash2, Utensils, Wallet, Banknote, QrCode, Ticket, X } from 'lucide-react';
import TodaySuggestion, { TodaySuggestionTeaser } from './TodaySuggestion';
import { remainingStock } from './recommendation';
import { useCatalog } from '../../shared/catalog/useCatalog';
import { reconcileCart } from '../../shared/catalog/catalogModel';
import { Badge, Empty, Feedback, FoodArt, PageHeading, Stepper } from '../shared/ClientUI';
import HomeDialog from '../shared/Dialog';
import { useSessionHome } from '../home/useSessionHome';
import {
  PAYMENT_METHODS, cancellationStatusLabel, createOrder, orderCanRequestCancellation, orderDate,
  orderItemStatusLabel, orderMoney, orderPaymentMethodLabel, orderPaymentStatusLabel, orderStatusLabel,
  previewVoucher, requestOrderCancellation,
} from '../../shared/orders/orderApi.js';
import { beginOrderIntent, clearOrderIntent } from './orderIntent';
import { createOrderPaymentQr } from './orderQr';
import { useClientOrderDetail, useClientOrders } from './useClientOrders';

const paymentOptions = [
  { id: PAYMENT_METHODS.Wallet, label: 'Ví NEXORA', Icon: Wallet, hint: 'Trừ tiền ngay khi đặt món.' },
  { id: PAYMENT_METHODS.Cash, label: 'Tiền mặt', Icon: Banknote, hint: 'Nhân viên thu tiền khi phục vụ.' },
  { id: PAYMENT_METHODS.ZaloPay, label: 'ZaloPay', Icon: QrCode, hint: 'Quét mã Sandbox, giữ chỗ 15 phút.' },
];

function OrderStatusBadge({ status }) {
  const tone = ['Cancelled', 'Expired'].includes(status) ? 'muted'
    : ['Pending', 'Mixed', 'AwaitingPayment'].includes(status) ? 'amber' : '';
  return <span className={`home-badge ${tone}`}><i/>{orderStatusLabel(status)}</span>;
}

function ZaloPayCheckoutDialog({ order, onClose, onReload }) {
  const { order: current } = useClientOrderDetail(order.id, { poll: true });
  const active = current ?? order;
  const qr = createOrderPaymentQr(active.payment.paymentUrl);
  const expired = active.payment.expiresAtUtc ? Date.parse(active.payment.expiresAtUtc) <= Date.now() : false;
  const paid = active.payment.paymentStatus === 'Paid' || active.payment.paymentStatus === 'NotRequired';
  const settled = ['Paid', 'NotRequired', 'Refunded', 'PartiallyRefunded', 'PendingCollection'].includes(active.payment.paymentStatus)
    && !['AwaitingPayment'].includes(active.status);
  useEffect(() => { if (paid) onReload(); }, [paid, onReload]);
  return <HomeDialog title={`Thanh toán đơn #${active.id}`} eyebrow="NEXORA KITCHEN / THANH TOÁN ZALOPAY" className="today-result-dialog" onClose={onClose}>
    <div className="today-prize-hero">
      <span className="today-prize-badge"><QrCode size={12}/> ZALOPAY SANDBOX</span>
      <h3>{orderMoney(active.payableAmount)}</h3>
      <p>Đơn #{active.id} · {active.items.length} món</p>
    </div>
    <div className="today-prize-checkout">
      {paid ? <p className="home-info-box" role="status"><CheckCircle2 size={17}/> Máy chủ đã xác minh thanh toán. Nhân viên sẽ nhận món để chuẩn bị.</p>
        : settled ? <p className="home-info-box" role="status">Đơn đã chuyển sang bước xử lý của nhân viên.</p>
          : active.payment.requiresReconciliation ? <p className="home-alert" role="alert">Chưa xác định được kết quả thanh toán. Vui lòng không thanh toán lại và liên hệ nhân viên để được đối soát.</p>
            : expired ? <p className="home-alert" role="alert">Đơn đã hết thời gian giữ chỗ. Nếu bạn đã thanh toán, hãy liên hệ nhân viên để đối soát.</p>
              : <p className="home-info-box" role="status">Quét mã bằng app ZaloPay Sandbox để thanh toán. Trang này tự kiểm tra lại trạng thái; không cần bấm thanh toán lần hai.</p>}
      {qr && !paid && <figure className="zalopay-payment-qr">
        <svg role="img" aria-label={`Mã QR ZaloPay Sandbox cho đơn #${active.id}`} viewBox={`0 0 ${qr.size} ${qr.size}`} width={qr.size * 3} height={qr.size * 3} shapeRendering="crispEdges" xmlns="http://www.w3.org/2000/svg">
          <rect width={qr.size} height={qr.size} fill="#fff"/><path d={qr.path} fill="#000"/>
        </svg>
        <figcaption>Hết hạn {active.payment.expiresAtUtc ? orderDate(active.payment.expiresAtUtc) : '—'}</figcaption>
      </figure>}
      {active.payment.paymentUrl && !paid && <a className="home-button primary" href={active.payment.paymentUrl} target="_blank" rel="noopener noreferrer">Mở ZaloPay Sandbox</a>}
      <div className="home-dialog-actions"><button type="button" className="home-button" onClick={onClose}>Đóng</button></div>
    </div>
  </HomeDialog>;
}

function CancellationRequestDialog({ order, onClose, onSent }) {
  const [reason, setReason] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState('');
  const guard = useRef(false);
  const items = order?.items ?? [];

  async function send() {
    if (guard.current) return;
    guard.current = true;
    setSending(true); setError('');
    try {
      await requestOrderCancellation(order.id, { reason: reason.trim() });
      onSent();
      onClose();
    } catch (failure) {
      setError(failure.message);
    } finally {
      guard.current = false;
      setSending(false);
    }
  }

  return <HomeDialog title={`Yêu cầu hủy đơn #${order?.id ?? ''}`} eyebrow="NEXORA KITCHEN / YÊU CẦU HỦY" onClose={onClose}>
    <p className="home-dialog-intro">Yêu cầu hủy chỉ gửi để nhân viên xem xét. Món, tồn và số dư ví của bạn chưa thay đổi.</p>
    {error && <p className="home-alert" role="alert">{error}</p>}
    <div className="client-cancel-items">
      {items.map(item => <div className="home-detail-row" key={item.id}>
        <span>{item.quantity} × {item.productNameSnapshot}<small>{orderMoney(item.unitPrice)} / phần</small></span>
        <strong>{orderMoney(item.netAmount)}</strong>
      </div>)}
    </div>
    <label className="order-voucher-field">
      <span className="home-sr-only">Lý do hủy</span>
      <input placeholder="Lý do hủy (bắt buộc)" value={reason} maxLength={250} onChange={e => setReason(e.target.value)}/>
    </label>
    <div className="home-dialog-actions">
      <button type="button" className="home-button" disabled={sending} onClick={onClose}>Đóng</button>
      <button type="button" className="home-button primary" disabled={sending || !reason.trim()} onClick={send}>
        {sending ? 'Đang gửi…' : 'Gửi yêu cầu hủy'}
      </button>
    </div>
  </HomeDialog>;
}

function OrderDetailDialog({ orderId, onClose }) {
  const { order, loading, error } = useClientOrderDetail(orderId);
  const [cancelling, setCancelling] = useState(false);
  const [cancelSent, setCancelSent] = useState(false);
  const items = order?.items ?? [];
  const total = order?.payableAmount ?? 0;
  const voucher = order?.voucher;
  const requests = order?.cancellationRequests ?? [];
  const canRequest = orderCanRequestCancellation(order);
  return <HomeDialog title={order ? `Chi tiết đơn #${order.id}` : 'Chi tiết đơn'} eyebrow="NEXORA KITCHEN / ĐƠN MÓN" onClose={onClose}>
    {loading && <p role="status">Đang tải đơn…</p>}
    {error && <p className="home-alert" role="alert">{error.message}</p>}
    {order && <>
      <p className="home-dialog-intro">{orderDate(order.createdAtUtc)} · {orderPaymentMethodLabel(order.payment.method)} · <OrderStatusBadge status={order.status}/></p>
      {items.map(item => <div className="client-order-detail-item" key={item.id}>
        <div className="home-detail-row"><span>{item.quantity} × {item.productNameSnapshot}<small>{orderMoney(item.unitPrice)} / phần</small></span><strong>{orderMoney(item.netAmount)}</strong></div>
        <div className="client-item-status"><span className="client-muted">{orderItemStatusLabel(item.status)}</span></div>
      </div>)}
      <div className="home-detail-row"><span>Tạm tính</span><strong>{orderMoney(order.subtotal)}</strong></div>
      {voucher && <div className="home-detail-row"><span>Giảm giá · {voucher.code}</span><strong>−{orderMoney(voucher.discountAmount)}</strong></div>}
      <div className="home-detail-row"><span>Thanh toán</span><strong>{orderPaymentStatusLabel(order.payment.paymentStatus)}</strong></div>
      {order.payment.outstandingAmount > 0 && <div className="home-detail-row"><span>Còn phải thu</span><strong>{orderMoney(order.payment.outstandingAmount)}</strong></div>}
      <div className="home-cart-total"><span>Tổng cần trả</span><strong>{orderMoney(total)}</strong></div>
      {order.payment.method === PAYMENT_METHODS.Cash && order.payment.paymentStatus === 'PendingCollection'
        && <p className="home-fine-print">Nhân viên sẽ thu tiền mặt khi phục vụ. Ví của bạn không bị trừ.</p>}
      {order.payment.requiresReconciliation && <p className="home-alert" role="alert">Khoản thanh toán đang được đối soát. Không thanh toán lại và không tạo đơn thay thế.</p>}
      {requests.length > 0 && <div className="client-cancel-requests">
        {requests.map(row => <div className="client-cancel-request" key={row.id}>
          <span>{cancellationStatusLabel(row.status)}</span>
          <small>{row.reason}</small>
          {row.resolutionReason && <small className="client-muted">Phản hồi: {row.resolutionReason}</small>}
        </div>)}
      </div>}
      {cancelSent && <p className="home-info-box" role="status">Đã gửi yêu cầu hủy. Nhân viên sẽ xử lý; món, tồn và ví của bạn chưa thay đổi.</p>}
      <div className="home-dialog-actions">
        {canRequest && <button type="button" className="home-button" onClick={() => setCancelling(true)}>Yêu cầu hủy món</button>}
        <button type="button" className="home-button" onClick={onClose}>Đóng</button>
      </div>
    </>}
    {cancelling && order && createPortal(
      <CancellationRequestDialog order={order} onClose={() => setCancelling(false)} onSent={() => setCancelSent(true)}/>,
      document.body,
    )}
  </HomeDialog>;
}
export function OrderingPage() {
  const { db, loading, error: catalogError, reload } = useCatalog();
  const home = useSessionHome();
  const orders = useClientOrders();
  const location = useLocation();
  const navigate = useNavigate();
  const [tab, setTab] = useState('menu');
  const [category, setCategory] = useState('all');
  const [suggestionCategory, setSuggestionCategory] = useState('all');
  const [query, setQuery] = useState('');
  const [cart, setCart] = useState({});
  const [notice, setNotice] = useState('');
  const [checkoutError, setCheckoutError] = useState('');
  const [paymentMethod, setPaymentMethod] = useState(PAYMENT_METHODS.Wallet);
  const [voucherCode, setVoucherCode] = useState('');
  const [voucherPreview, setVoucherPreview] = useState(null);
  const [voucherError, setVoucherError] = useState('');
  const [checkingVoucher, setCheckingVoucher] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [selectedOrder, setSelectedOrder] = useState(null);
  const [zalopayOrder, setZalopayOrder] = useState(null);
  const handoff = useRef(null);
  const submitGuard = useRef(false);

  useEffect(() => {
    if (loading || catalogError) return;
    setCart(current => reconcileCart(db, current));
  }, [db, loading, catalogError]);
  useEffect(() => {
    if (loading || catalogError || !location.state || handoff.current === location.key) return;
    handoff.current = location.key;
    const initial = {};
    for (const item of location.state.initialCartItems || []) {
      if (Number.isInteger(item.Quantity) && item.Quantity > 0) initial[item.ProductId] = item.Quantity;
    }
    setCart(reconcileCart(db, initial));
    navigate(location.pathname, { replace: true, state: null });
  }, [location.key, location.state, location.pathname, db, loading, catalogError, navigate]);

  const validCart = reconcileCart(db, cart);
  const items = useMemo(() => Object.entries(validCart)
    .map(([id, quantity]) => ({ product: db.products.find(p => p.id === Number(id)), quantity })), [db, validCart]);
  const total = items.reduce((sum, row) => sum + row.product.current_price * row.quantity, 0);
  const count = items.reduce((sum, row) => sum + row.quantity, 0);
  const products = db.products.filter(p => p.is_active && (category === 'all' || p.category_id === category) && p.name.toLocaleLowerCase('vi').includes(query.trim().toLocaleLowerCase('vi')));
  const sessionId = home.session?.gamingSessionId ?? null;
  const walletBalance = home.walletBalance;

  function quantity(id, value) { setCart(current => reconcileCart(db, { ...current, [id]: value })); }
  function addSuggestion(id, amount = 1) { quantity(id, (validCart[id] || 0) + amount); setNotice(`Đã thêm ${db.products.find(p => p.id === id)?.name} vào giỏ món.`); }
  function changeVoucher(value) {
    setVoucherCode(value);
    setVoucherPreview(null);
    setVoucherError('');
  }

  async function checkVoucher() {
    const code = voucherCode.trim();
    if (!code) { setVoucherError('Nhập mã voucher trước khi tính thử.'); return; }
    setCheckingVoucher(true); setVoucherError(''); setVoucherPreview(null);
    try {
      const preview = await previewVoucher({ code, items: Object.entries(validCart).map(([id, quantity]) => ({ productId: Number(id), quantity })) });
      setVoucherPreview(preview);
    } catch (failure) {
      setVoucherError(failure.message);
    } finally { setCheckingVoucher(false); }
  }

  const canSubmit = Boolean(sessionId) && count > 0 && !submitting
    && (voucherCode.trim() === '' || Boolean(voucherPreview));

  async function submitOrder() {
    if (submitGuard.current || !canSubmit) return;
    submitGuard.current = true;
    setSubmitting(true); setCheckoutError(''); setNotice('');
    const cartItems = Object.entries(validCart).map(([id, quantity]) => ({ productId: Number(id), quantity }));
    let intent = null;
    try {
      intent = beginOrderIntent({
        gamingSessionId: sessionId, items: cartItems, paymentMethod,
        voucherCode: voucherCode.trim(),
      });
      const order = await createOrder({
        gamingSessionId: sessionId, items: cartItems, paymentMethod,
        voucherCode: voucherCode.trim() || undefined,
      }, { idempotencyKey: intent.idempotencyKey });
      clearOrderIntent(intent.idempotencyKey);
      setCart({});
      setVoucherCode(''); setVoucherPreview(null); setVoucherError('');
      orders.reload();
      if (order.status === 'AwaitingPayment') {
        setZalopayOrder(order);
        setNotice(`Đơn #${order.id} đang chờ thanh toán ZaloPay.`);
      } else {
        setNotice(`Đã đặt món #${order.id}. ${order.payment.paymentStatus === 'PendingCollection' ? 'Nhân viên sẽ thu tiền mặt khi phục vụ.' : 'Máy chủ đã ghi nhận thanh toán.'}`);
        setTab('orders');
      }
    } catch (failure) {
      setCheckoutError(failure.message);
    } finally {
      submitGuard.current = false;
      setSubmitting(false);
    }
  }

  const orderRows = orders.items;

  return <div className="cafe-home client-module ordering-page">
    <PageHeading eyebrow="NEXORA KITCHEN" title={<>Nạp năng lượng, <span>tiếp trận.</span></>} description="Khám phá thực đơn và chọn món yêu thích.">
      <button className="home-button" disabled={loading} onClick={reload}><RefreshCw size={16}/> Tải lại thực đơn</button>
    </PageHeading>
    <Feedback notice={notice} error={checkoutError || catalogError} onClear={() => { setNotice(''); setCheckoutError(''); }}/>
    <div className="client-page-tabs" role="group" aria-label="Nội dung gọi món">
      <button className={tab === 'menu' ? 'selected' : ''} aria-pressed={tab === 'menu'} onClick={() => setTab('menu')}><Utensils size={16}/> Thực đơn</button>
      <button className={`today-tab ${tab === 'suggestion' ? 'selected' : ''}`} aria-pressed={tab === 'suggestion'} onClick={() => setTab('suggestion')}><Dices size={16}/> Hôm nay ăn gì?</button>
      <button className={tab === 'orders' ? 'selected' : ''} aria-pressed={tab === 'orders'} onClick={() => setTab('orders')}><History size={16}/> Đơn của tôi <span>{orderRows.length}</span></button>
    </div>
    {tab !== 'orders' && (loading ? <p role="status">Đang tải thực đơn…</p> : !catalogError && <div className="order-layout"><section className="order-menu-main">
      {tab === 'menu' ? <>
        <TodaySuggestionTeaser db={db} onOpen={() => setTab('suggestion')}/>
        <div className="client-menu-toolbar"><div className="client-category-tabs" role="group" aria-label="Danh mục món">{[{ id: 'all', name: 'Tất cả' }, ...db.product_categories].map(c => <button aria-pressed={category === c.id} className={category === c.id ? 'selected' : ''} key={c.id} onClick={() => setCategory(c.id)}>{c.name}<span>{c.id === 'all' ? db.products.length : db.products.filter(p => p.category_id === c.id).length}</span></button>)}</div><label className="home-search client-menu-search"><Search size={16}/><span className="home-sr-only">Tìm món</span><input placeholder="Tìm món bạn thích…" value={query} onChange={e => setQuery(e.target.value)}/></label></div>
        <div className="ordering-food-grid">{products.map(product => <article className="home-food-card" key={product.id}><FoodArt product={product}/><div className="home-food-body"><span className="home-food-category">{db.product_categories.find(c => c.id === product.category_id)?.name}</span><h3>{product.name}</h3><span className="order-stock-label">{remainingStock(db, product) ? `Còn ${remainingStock(db, product)} phần` : 'Hết hàng'}</span><div className="home-food-bottom"><strong>{orderMoney(product.current_price)}</strong>{validCart[product.id] ? <Stepper name={product.name} value={validCart[product.id]} max={Math.min(99, remainingStock(db, product))} onChange={v => quantity(product.id, v)}/> : <button className="home-add" disabled={!remainingStock(db, product)} aria-label={`Thêm ${product.name} vào giỏ`} onClick={() => quantity(product.id, 1)}><Plus size={18}/></button>}</div></div></article>)}</div>
        {!products.length && <Empty title="Chưa tìm thấy món">Thử tên khác hoặc chọn danh mục khác.</Empty>}
      </> : <TodaySuggestion db={db} category={suggestionCategory} onCategoryChange={setSuggestionCategory} cart={validCart} onAdd={addSuggestion} onBack={() => setTab('menu')}/>}
    </section><aside className="order-cart home-panel" aria-label="Giỏ món"><div className="client-panel-heading"><h2><ShoppingBag size={18}/> Giỏ món của bạn <span className="client-count">{count}</span></h2>{count > 0 && <button className="home-icon-button" onClick={() => setCart({})} aria-label="Xóa giỏ hàng"><Trash2 size={16}/></button>}</div><div className="order-cart-body">
      {!items.length ? <Empty title="Giỏ món đang trống">Chọn món từ thực đơn để thêm vào giỏ.</Empty> : <div className="order-cart-items">{items.map(({ product, quantity: qty }) => <div className="order-cart-line" key={product.id}><FoodArt product={product} small/><div><strong>{product.name}</strong><small>{orderMoney(product.current_price)}</small><Stepper name={product.name} value={qty} max={Math.min(99, remainingStock(db, product))} onChange={v => quantity(product.id, v)}/></div><button className="home-icon-button" aria-label={`Bỏ ${product.name}`} onClick={() => quantity(product.id, 0)}><Trash2 size={14}/></button></div>)}</div>}
      <div className="order-cart-total"><span>Tạm tính ({count} phần)</span><strong>{orderMoney(total)}</strong></div>
      {walletBalance !== null && walletBalance !== undefined && <div className="order-wallet"><Wallet size={15}/><span>Số dư ví</span><strong>{orderMoney(walletBalance)}</strong></div>}
      <fieldset className="order-payment-methods"><legend>Phương thức thanh toán</legend>{paymentOptions.map(({ id, label, Icon, hint }) => <label className={`order-payment-option${paymentMethod === id ? ' selected' : ''}`} key={id}><input type="radio" name="order-payment-method" value={id} checked={paymentMethod === id} onChange={() => setPaymentMethod(id)}/><Icon size={16}/><span><strong>{label}</strong><small>{hint}</small></span></label>)}</fieldset>
      <div className="order-voucher"><label className="order-voucher-field"><Ticket size={15}/><span className="home-sr-only">Mã voucher</span><input placeholder="Mã voucher (nếu có)" value={voucherCode} onChange={e => changeVoucher(e.target.value)}/></label>
        {voucherCode.trim() && <button type="button" className="home-button" disabled={checkingVoucher || !count} onClick={checkVoucher}>{checkingVoucher ? 'Đang tính…' : 'Tính thử'}</button>}
        {voucherPreview && <p className="home-info-box" role="status">Giảm {orderMoney(voucherPreview.discountAmount)} · còn trả {orderMoney(voucherPreview.totalAmount)}</p>}
        {voucherError && <p className="home-alert" role="alert">{voucherError}</p>}
      </div>
      {!sessionId && <p className="home-alert" role="alert">Bạn cần một phiên chơi đang hoạt động để đặt món. Vui lòng liên hệ quầy.</p>}
      <button className="home-button primary" disabled={!canSubmit} onClick={submitOrder}>{submitting ? 'Đang đặt món…' : 'Đặt món'}</button>
      <p className="order-cart-note">Giá và tổng tiền do máy chủ tính khi đặt. Thanh toán xong món mới được nhân viên nhận để làm.</p>
    </div></aside></div>)}
    {tab === 'orders' && <section className="client-orders-list">
      {orders.loading && <p role="status">Đang tải đơn của bạn…</p>}
      {orders.error && <p className="home-alert" role="alert">{orders.error.message}</p>}
      {!orders.loading && !orders.error && orderRows.map(order => <article className="home-panel" key={order.id}>
        <div className="client-panel-heading"><h2><ShoppingBag size={18}/> Đơn #{order.id}</h2><OrderStatusBadge status={order.status}/></div>
        <div className="client-order-card-body">
          <div className="client-order-summary"><span className="client-muted">{orderDate(order.createdAtUtc)}</span><strong>{orderMoney(order.payableAmount)}</strong></div>
          {order.items.map(item => <div className="client-order-line" key={item.id}><span>{item.quantity} × {item.productNameSnapshot}</span><Badge status={item.status}>{orderItemStatusLabel(item.status)}</Badge></div>)}
          <p className="client-muted">{orderPaymentMethodLabel(order.payment.method)} · {orderPaymentStatusLabel(order.payment.paymentStatus)}</p>
          <button className="home-text-button" onClick={() => setSelectedOrder(order.id)}>Xem chi tiết <ChevronRight size={15}/></button>
        </div>
      </article>)}
      {!orders.loading && !orders.error && !orderRows.length && <Empty title="Chưa có đơn nào">Đơn bạn đặt sẽ hiện ở đây.</Empty>}
    </section>}
    {selectedOrder && <OrderDetailDialog orderId={selectedOrder} onClose={() => setSelectedOrder(null)}/>}
    {zalopayOrder && <ZaloPayCheckoutDialog order={zalopayOrder} onClose={() => setZalopayOrder(null)} onReload={orders.reload}/>}
  </div>;
}
