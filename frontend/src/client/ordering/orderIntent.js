import { createIdempotencyKey } from '../../shared/idempotencyKey.js';

const INTENT_KEY = 'cybermanagement.order.intent.v1';

function readStorage(storage) {
  try { return storage.getItem(INTENT_KEY); } catch { return null; }
}

// A checkout intent keeps one idempotency key per cart, so a retry after a lost
// response reuses the same key instead of creating a second order.
export function readOrderIntent(storage = globalThis.sessionStorage) {
  const raw = readStorage(storage);
  if (!raw) return null;
  try {
    const intent = JSON.parse(raw);
    if (!intent || typeof intent.idempotencyKey !== 'string') return null;
    if (!Number.isInteger(intent.gamingSessionId) || intent.gamingSessionId <= 0) return null;
    if (!Array.isArray(intent.items) || !intent.items.length) return null;
    if (!['Wallet', 'Cash', 'ZaloPay'].includes(intent.paymentMethod)) return null;
    return intent;
  } catch { return null; }
}

export function beginOrderIntent(input, { storage = globalThis.sessionStorage, createKey = createIdempotencyKey } = {}) {
  const existing = readOrderIntent(storage);
  const items = (input.items || []).map(item => ({ productId: item.productId, quantity: item.quantity }));
  const sameCart = existing && existing.gamingSessionId === input.gamingSessionId
    && existing.paymentMethod === input.paymentMethod
    && (existing.voucherCode || '') === (input.voucherCode || '')
    && existing.items.length === items.length
    && existing.items.every((item, index) => item.productId === items[index].productId && item.quantity === items[index].quantity);
  if (sameCart) return existing;
  const key = createKey();
  if (typeof key !== 'string' || key.length < 8) throw new Error('Không tạo được khóa chống lặp cho đơn món.');
  const intent = {
    gamingSessionId: input.gamingSessionId,
    items,
    paymentMethod: input.paymentMethod,
    voucherCode: input.voucherCode || '',
    idempotencyKey: `checkout:${key}`,
  };
  try { storage.setItem(INTENT_KEY, JSON.stringify(intent)); } catch { /* An intent that cannot be persisted is still usable for this attempt. */ }
  return intent;
}

export function clearOrderIntent(idempotencyKey, storage = globalThis.sessionStorage) {
  const existing = readOrderIntent(storage);
  if (existing && existing.idempotencyKey === idempotencyKey) {
    try { storage.removeItem(INTENT_KEY); } catch { /* Ignore storage failures; the order is already committed. */ }
  }
}
