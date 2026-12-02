import { useCallback, useEffect, useRef, useState } from 'react';
import { useAuth } from '../../shared/auth/AuthContext';
import { fetchClientOrder, fetchClientOrders } from '../../shared/orders/orderApi.js';
import { useRealtime } from '../../shared/realtime/useRealtime';

const events = ['OrderChanged', 'WalletChanged'];
const empty = { items: [], totalCount: 0, loading: true, error: null };

// Orders always come from the server; the browser never keeps a local copy as evidence.
export function useClientOrders({ enabled = true } = {}) {
  const { principal, accessToken } = useAuth();
  const [state, setState] = useState(empty);
  const [revision, setRevision] = useState(0);
  const alive = useRef(false);
  const reload = useCallback(() => setRevision(value => value + 1), []);

  useEffect(() => {
    if (!enabled || principal?.type !== 'customer') { setState({ ...empty, loading: false }); return undefined; }
    const controller = new AbortController();
    alive.current = true;
    setState(previous => ({ ...previous, loading: true, error: null }));
    fetchClientOrders({ pageSize: 20, signal: controller.signal })
      .then(page => { if (!controller.signal.aborted) setState({ items: page.items, totalCount: page.totalCount, loading: false, error: null }); })
      .catch(error => { if (!controller.signal.aborted && error.name !== 'AbortError') setState({ items: [], totalCount: 0, loading: false, error }); });
    return () => { alive.current = false; controller.abort(); };
  }, [enabled, principal, revision]);

  useRealtime({
    enabled: enabled && principal?.type === 'customer',
    accessToken,
    events,
    onEvent: reload,
    onReady: reload,
  });

  return { ...state, reload };
}

// A single order detail read used for the detail dialog and the ZaloPay payment poll.
export function useClientOrderDetail(orderId, { poll = false } = {}) {
  const [order, setOrder] = useState(null);
  const [loading, setLoading] = useState(Boolean(orderId));
  const [error, setError] = useState(null);
  const alive = useRef(false);

  const load = useCallback(async (signal) => {
    if (!orderId) { setOrder(null); setLoading(false); return; }
    try {
      const result = await fetchClientOrder(orderId, { signal });
      if (!signal?.aborted) { setOrder(result); setError(null); }
    } catch (failure) {
      if (!signal?.aborted && failure.name !== 'AbortError') setError(failure);
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  }, [orderId]);

  useEffect(() => {
    const controller = new AbortController();
    alive.current = true;
    setLoading(Boolean(orderId));
    void load(controller.signal);
    return () => { alive.current = false; controller.abort(); };
  }, [load]);

  useEffect(() => {
    if (!poll || !orderId) return undefined;
    const timer = setInterval(() => { void load(); }, 4000);
    return () => clearInterval(timer);
  }, [poll, orderId, load]);

  return { order, loading, error, reload: () => load() };
}
