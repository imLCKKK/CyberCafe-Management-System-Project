import React, { useState } from 'react';
import { ChevronRight, History, ReceiptText, Utensils, WalletCards } from 'lucide-react';
import { fetchClientOrders } from '../../shared/orders/orderApi';
import { getCustomerWallet, walletTypeLabel } from '../../shared/customerWalletApi';
import { invoiceStatus, listInvoices } from '../../shared/invoices/invoiceApi';
import { useRealtimeQuery } from '../../shared/realtime/useRealtimeQuery';
import HomeDialog from '../shared/Dialog';
import { Badge, Empty } from '../shared/ClientUI';
import { dateTime, money } from '../shared/demoModel';

const loadWallet = signal => getCustomerWallet({ signal });
const loadInvoices = signal => listInvoices(false, signal);
const loadOrders = async signal => (await fetchClientOrders({ signal })).items;
const kinds = [['all', 'Tất cả'], ['order', 'Đơn món'], ['wallet', 'Giao dịch ví'], ['invoice', 'Hóa đơn']];
const orderLabels = { Pending: 'Đang chờ', Confirmed: 'Đã tiếp nhận', Cancelled: 'Đã hủy',
  Mixed: 'Đã xử lý một phần', AwaitingPayment: 'Chờ thanh toán', Expired: 'Hết hạn' };

export function HomeActivities({ navigate }) {
  const orders = useRealtimeQuery(loadOrders, { events: ['OrderChanged'] });
  const wallet = useRealtimeQuery(loadWallet, { events: ['WalletChanged', 'CounterTopUpChanged', 'OrderChanged'] });
  const invoices = useRealtimeQuery(loadInvoices, { events: ['InvoiceChanged', 'OrderChanged'] });
  const [filter, setFilter] = useState('all');
  const [showAll, setShowAll] = useState(false);
  const [selectedOrder, setSelectedOrder] = useState(null);
  const order = orders.data?.find(row => row.id === selectedOrder);
  const sources = { order: orders, wallet, invoice: invoices };
  const visible = kinds.slice(1).filter(([kind]) => filter === 'all' || filter === kind);
  const rows = [
    ...(orders.data || []).map(row => ({ ...row, kind: 'order', title: `Đơn món #GM${row.id}`,
      subtitle: row.items.map(item => `${item.quantity} × ${item.productNameSnapshot}`).join(', '), time: row.createdAtUtc,
      amount: row.payableAmount, label: orderLabels[row.status], Icon: Utensils })),
    ...(wallet.data?.transactions || []).map(row => ({ id: row.transactionId, kind: 'wallet',
      title: walletTypeLabel(row.type), subtitle: `Giao dịch #${row.transactionId}`, time: row.createdAtUtc,
      amount: row.amount, status: 'Paid', label: 'Đã ghi nhận', Icon: WalletCards })),
    ...(invoices.data || []).map(row => ({ ...row, kind: 'invoice', title: `Hóa đơn #${row.id}`,
      subtitle: row.gamingSessionId ? `Phiên #${row.gamingSessionId}` : 'Đơn món', time: row.issuedAt,
      amount: row.grossAmount, label: invoiceStatus(row.status), Icon: ReceiptText })),
  ].filter(row => filter === 'all' || filter === row.kind).sort((a, b) => Date.parse(b.time) - Date.parse(a.time));

  function open(row) {
    if (row.kind === 'order') setSelectedOrder(row.id);
    else navigate(row.kind === 'wallet' ? '/client/wallet' : '/client/invoices');
  }

  return <section className="home-activity-section" aria-labelledby="activity-title">
    <div className="home-section-heading"><h2 id="activity-title">Hoạt động gần đây</h2>
      {rows.length > 5 && <button className="home-text-button" onClick={() => setShowAll(value => !value)}>
        {showAll ? 'Thu gọn' : 'Xem tất cả'}<History size={15}/>
      </button>}
    </div>
    <div className="home-panel">
      <div className="home-tabs" role="group" aria-label="Lọc hoạt động">{kinds.map(([kind, label]) =>
        <button key={kind} aria-pressed={filter === kind} className={filter === kind ? 'selected' : ''}
          onClick={() => setFilter(kind)}>{label}</button>)}</div>
      {visible.map(([kind, label]) => {
        const source = sources[kind];
        if (source.loading) return <p key={kind} role="status">Đang tải {label.toLowerCase()}…</p>;
        if (source.error) return <div key={kind} className="home-alert" role="alert">
          {label} · {source.error} <button className="home-button" onClick={source.reload}>Thử lại {label.toLowerCase()}</button>
        </div>;
        return null;
      })}
      {rows.length > 0 ? <div className="home-table-wrap"><table className="home-table">
        <thead><tr><th>Giao dịch / đơn hàng</th><th>Thời gian</th><th>Số tiền</th><th>Trạng thái</th>
          <th><span className="home-sr-only">Chi tiết</span></th></tr></thead>
        <tbody>{(showAll ? rows : rows.slice(0, 5)).map(row => <tr key={`${row.kind}-${row.id}`}>
          <td><div className="home-activity-name"><span className={`home-activity-icon ${row.kind}`}><row.Icon size={18}/></span>
            <div><button onClick={() => open(row)}>{row.title}</button><small>{row.subtitle}</small></div></div></td>
          <td className="home-date">{dateTime(row.time)}</td>
          <td className={`home-amount ${row.kind === 'wallet' && row.amount > 0 ? 'positive' : ''}`}>
            {row.kind === 'wallet' && row.amount > 0 ? '+' : row.amount < 0 ? '−' : ''}{money(Math.abs(row.amount))}
          </td>
          <td><Badge status={row.status}>{row.label}</Badge></td>
          <td><button className="home-icon-button" aria-label={`Xem ${row.title}`} onClick={() => open(row)}><ChevronRight size={17}/></button></td>
        </tr>)}</tbody>
      </table></div> : visible.every(([kind]) => !sources[kind].loading && !sources[kind].error)
        && <Empty title="Chưa có hoạt động trong mục này"/>}
    </div>
    {order && <HomeDialog title={`Chi tiết đơn #GM${order.id}`} onClose={() => setSelectedOrder(null)}>
      <p className="home-dialog-intro">{dateTime(order.createdAtUtc)}{order.gamingSessionId && ` · Phiên #${order.gamingSessionId}`}</p>
      {order.items.length > 0 && <ul>{order.items.map(item =>
        <li key={item.id}>{item.quantity} × {item.productNameSnapshot} <Badge status={item.status}/></li>)}</ul>}
      <div className="home-detail-row"><span>Tổng phải thanh toán</span><strong>{money(order.payableAmount)}</strong></div>
      <Badge status={order.status}>{orderLabels[order.status]}</Badge>
    </HomeDialog>}
  </section>;
}
