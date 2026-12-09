import React from 'react';
import { Link } from 'react-router-dom';
import { ArrowRight, ChartNoAxesCombined, CircleDollarSign, Monitor, RefreshCw, ShoppingBag } from 'lucide-react';
import { getComputerData } from '../computers/computerApi';
import { getInventory } from '../inventory/inventoryApi';
import { useAuth } from '../../shared/auth/AuthContext';
import { fetchAdminOrders } from '../../shared/orders/orderApi';
import { apiRequest } from '../../shared/apiClient';
import { getSessions, sessionReconciliationReason } from '../../shared/sessionApi';
import { getTournaments } from '../../shared/tournamentApi';
import { useRealtimeQuery } from '../../shared/realtime/useRealtimeQuery';
import { AdminPage, StatCard, Panel, Status } from '../shared/AdminUI';
import { addDays, dayKey, money } from '../shared/adminModel';
import { DonutChart, TrendChart } from '../shared/Charts';

async function loadRevenue(signal) {
  const to = dayKey(new Date().toISOString());
  const from = addDays(to, -6);
  const report = await apiRequest(`/admin/reports?from=${from}&to=${to}`, { signal });
  if (report?.from !== from || report?.to !== to || !Array.isArray(report.daily) || report.daily.some(row => !row
    || !/^\d{4}-\d{2}-\d{2}$/.test(row.date) || !Number.isSafeInteger(row.gamingRevenue)
    || !Number.isSafeInteger(row.foodRevenue) || !Number.isSafeInteger(row.netRevenue))) {
    throw new Error('Dữ liệu doanh thu từ máy chủ không hợp lệ.');
  }
  const daily = new Map(report.daily.map(row => [row.date, row]));
  return Array.from({ length: 7 }, (_, index) => {
    const day = addDays(from, index);
    const row = daily.get(day);
    return { day, name: day.slice(5).split('-').reverse().join('/'),
      gaming: row?.gamingRevenue ?? 0, food: row?.foodRevenue ?? 0, total: row?.netRevenue ?? 0 };
  });
}
const loadOrders = async signal => (await fetchAdminOrders({ pageSize: 8, signal })).items;
async function loadTournaments(signal) {
  const rows = await getTournaments('admin', signal);
  if (!Array.isArray(rows)) throw new Error('Dữ liệu giải đấu từ máy chủ không hợp lệ.');
  return rows;
}

function QueryContent({ query, label, children }) {
  if (query.loading) return <p role="status">Đang tải {label}…</p>;
  if (query.error) return <div className="cafe-error" role="alert">{query.error}{' '}
    <button className="cafe-button" onClick={query.reload}>Thử lại</button>
  </div>;
  return query.data === null ? null : children;
}

export function DashboardPage() {
  const { principal } = useAuth();
  const can = permission => principal?.type === 'employee' && principal.permissions.includes(permission);
  const showComputers = can('computer.view');
  const showSessions = can('session.view');
  const showOrders = can('order.view');
  const showInventory = can('stockreceipt.view');
  const showRevenue = can('report.view');
  const showTournaments = can('tournament.view');
  const computers = useRealtimeQuery(getComputerData, { enabled: showComputers, events: ['ComputerChanged'] });
  const sessions = useRealtimeQuery(getSessions, { enabled: showSessions, events: ['SessionChanged'] });
  const orders = useRealtimeQuery(loadOrders, { enabled: showOrders, events: ['OrderChanged'] });
  const inventory = useRealtimeQuery(getInventory, { enabled: showInventory, events: ['InventoryChanged'] });
  const revenue = useRealtimeQuery(loadRevenue, {
    enabled: showRevenue, events: ['SessionChanged', 'OrderChanged'], pollMs: 30000,
  });
  const tournaments = useRealtimeQuery(loadTournaments, {
    enabled: showTournaments, events: ['TournamentChanged', 'RegistrationChanged'],
  });

  const machines = computers.data?.computers || [];
  const names = { Occupied: 'Đang dùng', Available: 'Còn trống', Maintenance: 'Bảo trì' };
  const occupied = machines.filter(pc => pc.Status === 'Occupied').length;
  const available = machines.filter(pc => pc.Status === 'Available').length;
  const maintenance = machines.filter(pc => pc.Status === 'Maintenance').length;
  const occupancy = machines.length ? Math.round(occupied / machines.length * 100) : 0;
  const active = sessions.data?.filter(row => row.status === 'Active' && !sessionReconciliationReason(row)) || [];
  const needsReconciliation = sessions.data?.filter(sessionReconciliationReason).length || 0;
  const machineBySession = new Map(active.map(session => [session.gamingSessionId, session.computerName]));
  const todayRevenue = revenue.data?.at(-1).total;
  const currentTournaments = tournaments.data?.filter(row => row.status === 'RegistrationOpen') || [];

  function reloadAll() {
    [computers, sessions, orders, inventory, revenue, tournaments].forEach(query => query.reload());
  }

  return <AdminPage live title={`Xin chào, ${principal?.username || 'nhân viên'}`} description="Tổng quan hoạt động tại quán."
    actions={<button className="cafe-button" onClick={reloadAll}><RefreshCw size={15}/>Làm mới</button>}>
    <div className="cafe-stats">
      {computers.data && <>
        <StatCard label="Máy đang hoạt động" value={occupied} suffix={`/${machines.length}`} icon={Monitor} progress={occupancy}/>
        <StatCard label="Tỷ lệ sử dụng máy" value={`${occupancy}%`} icon={ChartNoAxesCombined} progress={occupancy}/>
      </>}
      {sessions.data && <StatCard label="Phiên đang mở" value={active.length} icon={Monitor}/>}
      {orders.data && <StatCard label="Đơn món gần đây" value={orders.data.length} icon={ShoppingBag}/>}
      {revenue.data && <StatCard label="Doanh thu hôm nay" value={money(todayRevenue)} icon={CircleDollarSign}/>}
    </div>
    <div className="cafe-dashboard-grid">
      {showComputers && <Panel title="Sơ đồ máy tính" actions={<Link className="cafe-text-button" to="/admin/computers">Quản lý máy <ArrowRight size={14}/></Link>}>
        <QueryContent query={computers} label="máy tính">
          {machines.length === 0 ? <p>Chưa có máy tính.</p> : <>
            <div className="cafe-station-map">{machines.map(pc =>
              <Link key={pc.ComputerId} to={`/admin/computers?computer=${pc.ComputerId}`}
                className={`cafe-map-link ${pc.Status.toLowerCase()}`} aria-label={`Xem ${pc.ComputerName}`}>
                <span>{pc.ComputerName}</span><Status value={pc.Status}>{names[pc.Status]}</Status>
              </Link>)}</div>
            <div className="cafe-legend"><span><i className="occupied"/>Đang dùng <b>{occupied}</b></span>
              <span><i className="available"/>Còn trống <b>{available}</b></span>
              <span><i className="maintenance"/>Bảo trì <b>{maintenance}</b></span></div>
          </>}
        </QueryContent>
      </Panel>}
      {showOrders && <Panel title="Đơn món gần đây" actions={<Link className="cafe-text-button" to="/admin/orders">Quản lý đơn món <ArrowRight size={14}/></Link>}>
        <QueryContent query={orders} label="đơn món">
          {orders.data?.length === 0 && <p>Chưa có đơn món.</p>}
          <div className="cafe-order-list">{orders.data?.map(order => <div className="cafe-order" key={order.id}>
            <span className="cafe-order-pc">GM{order.id}</span>
            <div className="cafe-order-info"><strong>{order.items.map(item => item.productNameSnapshot).join(', ') || 'Đơn món'}</strong>
              <small>{[machineBySession.get(order.gamingSessionId) || (order.gamingSessionId && `Phiên #${order.gamingSessionId}`),
                `${order.items.reduce((sum, item) => sum + item.quantity, 0)} phần`,
                showRevenue && money(order.payableAmount)].filter(Boolean).join(' · ')}</small></div>
            <Status value={order.status}/>
          </div>)}</div>
        </QueryContent>
      </Panel>}
    </div>
    <div className="admin-grid-two" style={{ marginTop: 24 }}>
      {showSessions && <Panel title="Phiên đang mở">
        <QueryContent query={sessions} label="phiên">
          {needsReconciliation > 0 && <p role="status">Có {needsReconciliation} phiên cần đối soát.</p>}
          {active.length === 0 && <p>Chưa có phiên đang mở.</p>}
          <div className="cafe-order-list">{active.map(session => <div className="cafe-order" key={session.gamingSessionId}>
            <div className="cafe-order-info"><strong>{session.computerName}</strong><small>Phiên #{session.gamingSessionId}</small></div>
            <span>{money(session.totalCost)} đã thu</span>
          </div>)}</div>
        </QueryContent>
      </Panel>}
      {computers.data && machines.length > 0 && <Panel title="Công suất máy"><DonutChart label="máy tính"
        data={Object.entries({ Occupied: occupied, Available: available, Maintenance: maintenance }).map(([status, value]) => ({ name: names[status], value }))}/></Panel>}
      {showRevenue && <Panel title="Doanh thu 7 ngày gần nhất" description="Khoản thu dịch vụ sau hoàn tiền.">
        <QueryContent query={revenue} label="doanh thu">
          {revenue.data?.some(row => row.gaming || row.food) ? <TrendChart data={revenue.data}
            series={[{ key: 'gaming', name: 'Tiền máy' }, { key: 'food', name: 'Đơn món' }]}/>
            : <p>Chưa có doanh thu dịch vụ trong 7 ngày qua.</p>}
        </QueryContent>
      </Panel>}
      {showTournaments && <Panel title="Giải đang mở đăng ký" actions={<Link className="cafe-button" to="/admin/tournaments">Xem giải đấu</Link>}>
        <QueryContent query={tournaments} label="giải đấu">
          {currentTournaments.length > 0 ? <ul>{currentTournaments.map(row =>
            <li key={row.id}>{row.name} · {row.registeredCount} người đăng ký</li>)}</ul> : <p>Chưa có giải đang mở đăng ký.</p>}
        </QueryContent>
      </Panel>}
    </div>
    {showInventory && <div className="admin-note-box"><QueryContent query={inventory} label="tồn kho">
      Có <strong>{inventory.data?.filter(row => row.isActive && row.stockQuantity === 0).length}</strong> mặt hàng đang bán đã hết tồn.
      {' '}<Link className="admin-link" to="/admin/inventory">Mở kho</Link>
    </QueryContent></div>}
  </AdminPage>;
}
