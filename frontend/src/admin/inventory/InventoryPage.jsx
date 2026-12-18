import React, { useCallback, useEffect, useRef, useState } from 'react';
import { AlertTriangle, ArrowDownToLine, Boxes, Package, RefreshCw } from 'lucide-react';
import { Modal } from '../computers/components/CafeUI';
import { AdminPage, ExportButton, Filter, Notice, Panel, StatCard, Status, Table, Toolbar } from '../shared/AdminUI';
import { matches, money } from '../shared/adminModel';
import { useAuth } from '../../shared/auth/AuthContext';
import { createIdempotencyKey } from '../../shared/idempotencyKey';
import { useRealtime } from '../../shared/realtime/useRealtime';
import {
  createInventoryMovement,
  getInventory,
  getInventoryMovements,
  inventoryDateTime,
  MAX_MANUAL_DELTA,
  movementStatusTone,
  movementTypeLabel,
  updateProductStatus,
} from './inventoryApi';

const DEFAULT_HISTORY_FILTERS = { query: '', type: 'all', productId: 'all', orderId: '', from: '', to: '' };

function MovementDialog({ items, initialProductId, canReceive, canAdjust, onSaved, onClose }) {
  const allowedTypes = [
    ...(canReceive ? [['Receive', 'Nhập kho (Receive)']] : []),
    ...(canAdjust ? [['Adjust', 'Điều chỉnh tồn (Adjust)']] : []),
  ];
  const [productId, setProductId] = useState(String(initialProductId || items[0]?.id || ''));
  const [type, setType] = useState(allowedTypes[0]?.[0] || 'Receive');
  const [quantityDelta, setQuantityDelta] = useState('10');
  const [reason, setReason] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [uncertain, setUncertain] = useState(false);
  const [key] = useState(createIdempotencyKey);
  const sending = useRef(false);

  const selectedProduct = items.find(item => String(item.id) === String(productId));
  const parsedDelta = Number(quantityDelta);
  const validPreview = selectedProduct && Number.isSafeInteger(parsedDelta) && parsedDelta !== 0;
  const projectedStock = validPreview ? selectedProduct.stockQuantity + parsedDelta : null;

  async function submit(event) {
    event.preventDefault();
    if (sending.current) return;
    const pid = Number(productId);
    const delta = Number(quantityDelta);
    const trimmedReason = reason.trim();
    if (!Number.isSafeInteger(pid) || pid <= 0) {
      setError('Vui lòng chọn sản phẩm hợp lệ.'); return;
    }
    if (!Number.isSafeInteger(delta) || delta === 0 || Math.abs(delta) > MAX_MANUAL_DELTA) {
      setError(`Số lượng thay đổi phải là số nguyên khác 0 trong [-${MAX_MANUAL_DELTA}, ${MAX_MANUAL_DELTA}].`); return;
    }
    if (type === 'Receive' && delta < 0) {
      setError('Nhập kho yêu cầu số lượng dương.'); return;
    }
    if (trimmedReason.length < 1 || trimmedReason.length > 200) {
      setError('Lý do phải có từ 1 đến 200 ký tự.'); return;
    }
    sending.current = true;
    setBusy(true);
    setError('');
    try {
      const saved = await createInventoryMovement(
        { productId: pid, type, quantityDelta: delta, reason: trimmedReason },
        key,
      );
      onSaved(saved);
    } catch (failure) {
      const unknown = failure.status === 0 || failure.status >= 500;
      setUncertain(unknown);
      setError(unknown
        ? 'Chưa xác nhận được kết quả. Bấm Thử lại để dùng đúng khóa ban đầu, tránh ghi kho hai lần.'
        : failure.message || 'Không thể lưu phiếu kho.');
    } finally {
      sending.current = false;
      setBusy(false);
    }
  }

  return <Modal title="Tạo phiếu kho" onClose={onClose}>
    <form className="cafe-form admin-form" onSubmit={submit}>
      <p className="admin-form-note">Thao tác ghi nhận vào SQL Server kèm khóa chống lặp Idempotency-Key. Tồn kho không được âm.</p>
      {error && <div className="cafe-error" role="alert">{error}</div>}
      <label className="admin-field-full">Sản phẩm
        <select name="productId" value={productId} disabled={busy || uncertain} onChange={event => setProductId(event.target.value)} required>
          {items.map(item => <option key={item.id} value={item.id}>{item.name} (#SP{item.id} · tồn {item.stockQuantity})</option>)}
        </select>
      </label>
      <label>Loại phiếu
        <select name="type" value={type} disabled={busy || uncertain} onChange={event => setType(event.target.value)}>
          {allowedTypes.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </select>
      </label>
      <label>Số lượng thay đổi
        <input
          name="quantityDelta"
          type="number"
          step={1}
          min={type === 'Receive' ? 1 : -MAX_MANUAL_DELTA}
          max={MAX_MANUAL_DELTA}
          value={quantityDelta}
          disabled={busy || uncertain}
          onChange={event => setQuantityDelta(event.target.value)}
          required
        />
        <small>{type === 'Receive' ? 'Nhập số nguyên dương.' : 'Số dương để cộng thêm, số âm để trừ bớt.'}{projectedStock !== null ? ` Tồn dự kiến: ${projectedStock}.` : ''}</small>
      </label>
      <label className="admin-field-full">Lý do (1–200 ký tự)
        <textarea name="reason" rows={3} maxLength={200} value={reason} disabled={busy || uncertain} onChange={event => setReason(event.target.value)} required placeholder="Ví dụ: Nhập hàng nhà cung cấp hoặc kiểm kê cuối ca"/>
      </label>
      <div className="cafe-dialog-actions">
        <button type="button" className="cafe-button" disabled={busy} onClick={onClose}>Đóng</button>
        <button type="submit" className="cafe-button primary" disabled={busy}>
          {busy ? 'Đang lưu…' : uncertain ? 'Thử lại' : 'Lưu phiếu & cập nhật tồn'}
        </button>
      </div>
    </form>
  </Modal>;
}

export function InventoryPage() {
  const { principal, accessToken } = useAuth();
  const canRead = principal?.type === 'employee' && principal.permissions.includes('stockreceipt.view');
  const canReceive = canRead && principal.permissions.includes('stockreceipt.create');
  const canAdjust = canRead && principal.permissions.includes('inventory.adjust');
  const canCreateMovement = canReceive || canAdjust;
  const canToggleStatus = canRead && principal.permissions.includes('product.manage');

  const [tab, setTab] = useState('stock');
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [actionError, setActionError] = useState('');
  const [query, setQuery] = useState('');
  const [stockFilter, setStockFilter] = useState('all');
  const [historyFilters, setHistoryFilters] = useState(DEFAULT_HISTORY_FILTERS);
  const [movements, setMovements] = useState([]);
  const [movementsLoading, setMovementsLoading] = useState(false);
  const [movementsError, setMovementsError] = useState('');
  const [movementModal, setMovementModal] = useState(null);
  const [togglingId, setTogglingId] = useState(null);
  const [reload, setReload] = useState(0);
  const refreshInventory = useCallback(() => setReload(value => value + 1), []);
  useRealtime({ enabled: canRead, accessToken, events: ['InventoryChanged'],
    onEvent: refreshInventory, onReady: refreshInventory });

  const invalidHistoryRange = Boolean(historyFilters.from && historyFilters.to && historyFilters.from > historyFilters.to);
  const invalidOrderId = Boolean(historyFilters.orderId.trim() && (!Number.isSafeInteger(Number(historyFilters.orderId.trim())) || Number(historyFilters.orderId.trim()) <= 0));
  const movementQueryFilters = invalidHistoryRange || invalidOrderId ? null : {
    productId: historyFilters.productId !== 'all' ? Number(historyFilters.productId) : null,
    type: historyFilters.type !== 'all' ? historyFilters.type : null,
    orderId: historyFilters.orderId.trim() ? Number(historyFilters.orderId.trim()) : null,
    from: historyFilters.from || null,
    to: historyFilters.to || null,
    query: historyFilters.query.trim() || null,
  };
  const movementFilterKey = JSON.stringify(movementQueryFilters);

  useEffect(() => {
    if (!canRead) { setItems([]); setLoading(false); return undefined; }
    const controller = new AbortController();
    setLoading(true);
    setError('');
    setItems([]);
    getInventory(controller.signal)
      .then(data => { if (!controller.signal.aborted) setItems(data); })
      .catch(reason => {
        if (!controller.signal.aborted) setError(reason.status === 403
          ? 'Bạn không có quyền xem tồn kho.'
          : 'Không tải được tồn kho. Vui lòng thử lại.');
      })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [canRead, principal, reload]);

  useEffect(() => {
    if (!canRead || tab !== 'history' || invalidHistoryRange || invalidOrderId) return undefined;
    const controller = new AbortController();
    setMovementsLoading(true);
    setMovementsError('');
    getInventoryMovements(movementQueryFilters, controller.signal)
      .then(data => { if (!controller.signal.aborted) setMovements(data); })
      .catch(reason => {
        if (!controller.signal.aborted) {
          setMovements([]);
          setMovementsError(reason.status === 403
            ? 'Bạn không có quyền xem lịch sử kho.'
            : reason.message || 'Không tải được lịch sử biến động kho.');
        }
      })
      .finally(() => { if (!controller.signal.aborted) setMovementsLoading(false); });
    return () => controller.abort();
  }, [canRead, principal, tab, reload, movementFilterKey, invalidHistoryRange, invalidOrderId]);

  const filteredItems = items.filter(item => matches(query, item.name, item.id, `SP${item.id}`)
    && (stockFilter !== 'active' || item.isActive)
    && (stockFilter !== 'low' || item.stockQuantity <= 5)
    && (stockFilter !== 'empty' || item.stockQuantity === 0)
    && (stockFilter !== 'inactive' || !item.isActive));

  const productNameById = Object.fromEntries(items.map(item => [item.id, item.name]));

  async function handleToggleStatus(item) {
    if (!canToggleStatus || togglingId !== null) return;
    setTogglingId(item.id);
    setActionError('');
    setNotice('');
    try {
      const updated = await updateProductStatus(item.id, !item.isActive);
      setItems(current => current.map(row => (row.id === updated.id ? updated : row)));
      setNotice(updated.isActive ? `Đã mở bán lại ${updated.name}.` : `Đã ngừng bán ${updated.name}.`);
    } catch (failure) {
      setActionError(failure.message || 'Không thể cập nhật trạng thái bán.');
    } finally {
      setTogglingId(null);
    }
  }

  function traceOrder(orderId) {
    setHistoryFilters({ ...DEFAULT_HISTORY_FILTERS, orderId: String(orderId) });
    setTab('history');
  }

  return <AdminPage live title="Quản lý kho" description="Nhập kho, điều chỉnh tồn, kiểm soát trạng thái bán và truy vết lịch sử biến động từ SQL."
    actions={canRead && <>
      <button type="button" className="cafe-button" disabled={loading || movementsLoading} onClick={() => setReload(value => value + 1)}><RefreshCw size={16}/>Tải lại</button>
      {canCreateMovement && <button type="button" className="cafe-button primary" disabled={loading || items.length === 0} onClick={() => { setNotice(''); setActionError(''); setMovementModal({ productId: items[0]?.id }); }}><ArrowDownToLine size={16}/>Tạo phiếu kho</button>}
    </>}>
    {!canRead ? <div className="cafe-error" role="alert">Bạn không có quyền xem tồn kho.</div>
      : loading ? <p role="status">Đang tải tồn kho…</p>
      : error ? <div className="cafe-error" role="alert">{error}</div>
      : <>
        <Notice notice={notice} error={actionError} clear={() => { setNotice(''); setActionError(''); }}/>
        <div className="cafe-stats">
          <StatCard label="Mặt hàng trong kho" value={items.length} icon={Package}/>
          <StatCard label="Tổng số lượng" value={items.reduce((sum, item) => sum + item.stockQuantity, 0)} icon={Boxes}/>
          <StatCard label="Hết hàng" value={items.filter(item => item.stockQuantity === 0).length} icon={AlertTriangle}/>
          <StatCard label="Ngừng bán" value={items.filter(item => !item.isActive).length} icon={Package}/>
        </div>
        <div className="admin-tabs">
          <button type="button" aria-pressed={tab === 'stock'} onClick={() => setTab('stock')}>Tồn kho</button>
          <button type="button" aria-pressed={tab === 'history'} onClick={() => setTab('history')}>Lịch sử biến động</button>
        </div>
        {tab === 'stock' ? <Panel title="Danh sách tồn kho" description="Đơn món trừ tồn khi đặt; hủy hoặc hết hạn sẽ hoàn tồn tương ứng."
          actions={<ExportButton filename="kho-ton.csv" headers={['Mã SP', 'Tên sản phẩm', 'Số lượng tồn', 'Giá bán', 'Trạng thái bán']}
            rows={filteredItems.map(item => [`SP${item.id}`, item.name, item.stockQuantity, item.currentPrice, item.isActive ? 'Đang bán' : 'Ngừng bán'])} onError={setActionError}/>}>
          <Toolbar query={query} onQuery={setQuery} placeholder="Tìm mã hoặc tên sản phẩm…" onReset={() => { setQuery(''); setStockFilter('all'); }}>
            <Filter label="Trạng thái" value={stockFilter} onChange={setStockFilter}
              options={[['all', 'Tất cả'], ['active', 'Đang bán'], ['low', 'Sắp hết (≤ 5)'], ['empty', 'Hết hàng'], ['inactive', 'Ngừng bán']]}/>
          </Toolbar>
          {items.length === 0 ? <p role="status">Chưa có sản phẩm trong kho.</p>
            : filteredItems.length === 0 ? <p role="status">Không có sản phẩm phù hợp bộ lọc.</p>
            : <Table rows={filteredItems} resetKey={query + stockFilter} columns={[
              { key: 'name', label: 'Sản phẩm', sortValue: item => item.name, render: item => <><strong>{item.name}</strong><small>#SP{item.id}</small></> },
              { key: 'stockQuantity', label: 'Số lượng tồn', sortValue: item => item.stockQuantity, render: item => <strong className={item.stockQuantity <= 5 ? 'admin-low-stock' : ''}>{item.stockQuantity}</strong> },
              { key: 'currentPrice', label: 'Giá bán', sortValue: item => item.currentPrice, render: item => money(item.currentPrice) },
              { key: 'isActive', label: 'Trạng thái bán', render: item => <Status value={item.isActive ? 'Active' : 'Inactive'}>{item.isActive ? 'Đang bán' : 'Ngừng bán'}</Status> },
              ...((canCreateMovement || canToggleStatus) ? [{
                key: 'actions', label: 'Thao tác', render: item => <div className="admin-actions">
                  {canCreateMovement && <button type="button" className="cafe-button" onClick={() => { setNotice(''); setActionError(''); setMovementModal({ productId: item.id }); }}>Nhập / Điều chỉnh</button>}
                  {canToggleStatus && <button type="button" className="cafe-button" disabled={togglingId !== null} onClick={() => handleToggleStatus(item)}>
                    {togglingId === item.id ? 'Đang lưu…' : item.isActive ? 'Ngừng bán' : 'Mở bán'}
                  </button>}
                </div>,
              }] : []),
            ]}/>}
        </Panel> : <Panel title="Lịch sử biến động kho" description="Tối đa 500 biến động gần nhất theo bộ lọc SQL (giờ Việt Nam UTC+07:00). Biến động từ đơn truy ngược được theo mã đơn và dòng món."
          actions={<ExportButton filename="kho-lich-su.csv"
            headers={['Mã phiếu', 'Thời gian (UTC+07:00)', 'Mã SP', 'Sản phẩm', 'Loại', 'Thay đổi', 'Trước', 'Sau', 'Mã đơn', 'Dòng món', 'Lý do', 'Người thực hiện']}
            rows={movements.map(row => [`K${row.id}`, inventoryDateTime(row.recordedAt), `SP${row.productId}`, row.productName || productNameById[row.productId] || `#SP${row.productId}`, movementTypeLabel(row.type), row.quantityDelta, row.stockBefore, row.stockAfter, row.orderId ? `DH${row.orderId}` : '', row.orderItemId ?? '', row.reason, row.employeeName || (row.employeeId ? `NV${row.employeeId}` : 'Hệ thống / Khách')])}
            onError={setActionError}/>}>
          <Toolbar query={historyFilters.query} onQuery={value => setHistoryFilters(current => ({ ...current, query: value }))}
            placeholder="Tìm mã phiếu, sản phẩm, lý do…" onReset={() => setHistoryFilters(DEFAULT_HISTORY_FILTERS)}>
            <Filter label="Loại biến động" value={historyFilters.type} onChange={value => setHistoryFilters(current => ({ ...current, type: value }))}
              options={[['all', 'Tất cả loại'], ['Receive', 'Nhập kho'], ['Adjust', 'Điều chỉnh'], ['Sale', 'Xuất theo đơn'], ['Return', 'Hoàn từ đơn']]}/>
            <Filter label="Sản phẩm" value={historyFilters.productId} onChange={value => setHistoryFilters(current => ({ ...current, productId: value }))}
              options={[['all', 'Tất cả sản phẩm'], ...items.map(item => [String(item.id), `${item.name} (#SP${item.id})`])]}/>
            <input aria-label="Lọc theo mã đơn" placeholder="Mã đơn…" inputMode="numeric" style={{ maxWidth: 120 }} value={historyFilters.orderId}
              onChange={event => setHistoryFilters(current => ({ ...current, orderId: event.target.value }))}/>
            <input type="date" aria-label="Từ ngày" aria-invalid={invalidHistoryRange || undefined} value={historyFilters.from}
              onChange={event => setHistoryFilters(current => ({ ...current, from: event.target.value }))}/>
            <input type="date" aria-label="Đến ngày" aria-invalid={invalidHistoryRange || undefined} value={historyFilters.to}
              onChange={event => setHistoryFilters(current => ({ ...current, to: event.target.value }))}/>
          </Toolbar>
          {invalidHistoryRange && <div className="cafe-error" role="alert">Ngày bắt đầu phải bằng hoặc trước ngày kết thúc.</div>}
          {invalidOrderId && <div className="cafe-error" role="alert">Mã đơn phải là số nguyên dương.</div>}
          {movementsLoading ? <p role="status">Đang tải lịch sử kho…</p>
            : movementsError ? <div className="cafe-error" role="alert">{movementsError}</div>
            : !invalidHistoryRange && !invalidOrderId && <Table rows={movements} resetKey={movementFilterKey} empty="Chưa có biến động kho phù hợp." columns={[
              { key: 'id', label: 'Phiếu', render: row => <><strong>#K{row.id}</strong><small>{inventoryDateTime(row.recordedAt)}</small></> },
              { key: 'product', label: 'Sản phẩm', render: row => <><strong>{row.productName || productNameById[row.productId] || `SP #${row.productId}`}</strong><small>#SP{row.productId}</small></> },
              { key: 'type', label: 'Loại', render: row => <Status value={movementStatusTone(row.type)}>{movementTypeLabel(row.type)}</Status> },
              { key: 'quantityDelta', label: 'Thay đổi', render: row => <strong>{row.quantityDelta > 0 ? '+' : ''}{row.quantityDelta}</strong> },
              { key: 'balance', label: 'Trước → Sau', render: row => `${row.stockBefore} → ${row.stockAfter}` },
              { key: 'source', label: 'Nguồn / Đơn', render: row => row.orderId
                ? <><strong>#Đơn {row.orderId}</strong><small>Dòng #{row.orderItemId}</small><button type="button" className="admin-link" onClick={() => traceOrder(row.orderId)}>Truy đơn</button></>
                : <small>Thủ công</small> },
              { key: 'reason', label: 'Lý do & Người thao tác', render: row => <>{row.reason}<small>{row.employeeName || (row.employeeId ? `NV#${row.employeeId}` : 'Hệ thống / Khách')}</small></> },
            ]}/>}
        </Panel>}
      </>}
    {movementModal && canCreateMovement && <MovementDialog
      items={items}
      initialProductId={movementModal.productId}
      canReceive={canReceive}
      canAdjust={canAdjust}
      onClose={() => setMovementModal(null)}
      onSaved={saved => {
        setMovementModal(null);
        setNotice(`Đã ghi nhận phiếu #K${saved.id} (${saved.stockBefore} → ${saved.stockAfter}).`);
        setReload(value => value + 1);
      }}
    />}
  </AdminPage>;
}
