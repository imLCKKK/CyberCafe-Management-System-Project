import React from 'react';
import { customerDate, walletMoney, walletTypeLabel } from './customerWalletApi.js';
import './wallet-history.css';

const walletTypes = ['TopUp', 'CounterTopUp', 'GamingCharge', 'OrderPayment', 'OrderRefund', 'TournamentFee', 'Adjustment'];
const referenceLabels = {
  CounterTopUp: 'Yêu cầu nạp', ZaloPayTopUp: 'Mã nạp ZaloPay', SessionCharge: 'Khoản phí phiên',
  Order: 'Đơn', OrderDetail: 'Dòng món', TournamentRegistration: 'Đăng ký giải',
};

export function WalletHistoryFilter({ type, onType }) {
  return <label className="wallet-history-filter">Loại giao dịch{' '}
    <select value={type} onChange={(event) => onType(event.target.value)}>
      <option value="">Tất cả</option>
      {walletTypes.map((value) => <option key={value} value={value}>{walletTypeLabel(value)}</option>)}
    </select>
  </label>;
}

export function CustomerPagination({ data, onPage, label = 'Trang' }) {
  const pages = Math.max(1, Math.ceil(data.totalCount / data.pageSize));
  return <div className="admin-pagination"><span>{data.totalCount} bản ghi · {label} {data.page} / {pages}</span><div>
    <button className="cafe-button home-button" disabled={data.page <= 1} onClick={() => onPage(data.page - 1)} aria-label={`${label} trước`}>Trước</button>
    <button className="cafe-button home-button" disabled={data.page >= pages} onClick={() => onPage(data.page + 1)} aria-label={`${label} sau`}>Sau</button>
  </div></div>;
}

export function WalletHistory({ wallet, onPage, type = '' }) {
  return <div className="customer-wallet-history"><div className="home-table-wrap cafe-table-wrap" tabIndex={0} role="region" aria-label="Lịch sử giao dịch ví"><table className="home-table cafe-table client-data-table"><thead><tr>
    <th>Giao dịch</th><th>Thời gian</th><th>Số tiền</th><th>Số dư sau</th>
  </tr></thead><tbody>{wallet.transactions.map((row) => <tr key={row.transactionId}>
    <td><strong>{walletTypeLabel(row.type)}</strong><small className="client-table-sub">GD{row.transactionId}{row.description ? ` · ${row.description}` : ''}</small>
      {row.sourceId && <small className="client-table-sub">{referenceLabels[row.sourceType] || 'Nguồn'} {row.sourceId}</small>}
      {row.originalDebitId && <small className="client-table-sub">Hoàn cho GD{row.originalDebitId}</small>}</td>
    <td>{customerDate(row.createdAtUtc)}</td><td className={row.amount > 0 ? 'client-positive' : ''}>{row.amount > 0 ? '+' : ''}{walletMoney(row.amount)}</td><td>{walletMoney(row.balanceAfter)}</td>
  </tr>)}</tbody></table></div>
  {!wallet.transactions.length && <div className="home-empty cafe-empty"><h3>{type ? 'Không có giao dịch phù hợp' : 'Chưa có giao dịch ví'}</h3></div>}
  <CustomerPagination data={wallet} onPage={onPage} label="Trang lịch sử"/></div>;
}
