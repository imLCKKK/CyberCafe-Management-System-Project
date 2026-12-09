import { useCallback, useEffect, useRef, useState } from 'react';
import { useAuth } from '../auth/AuthContext';
import { useRealtime } from './useRealtime';

export function useRealtimeQuery(load, { enabled = true, events = [], pollMs = 0 } = {}) {
  const { accessToken, principal, loading: authLoading } = useAuth();
  const active = enabled && !authLoading && Boolean(principal);
  const [result, setResult] = useState(null);
  const request = useRef(null);
  const reload = useCallback(() => request.current?.(), []);
  useEffect(() => {
    if (!active) return;
    const controller = new AbortController();
    let running = false;
    let pending = false;
    async function refresh() {
      if (controller.signal.aborted) return;
      if (running) { pending = true; return; }
      running = true;
      const identity = { accessToken, principal, load };
      setResult(previous => previous?.accessToken === accessToken && previous?.principal === principal
        && previous?.load === load && previous.data !== null
        ? previous : { ...identity, data: null, error: '', loading: true });
      try {
        const data = await load(controller.signal);
        if (!controller.signal.aborted) setResult({ ...identity, data, error: '', loading: false });
      } catch (error) {
        if (!controller.signal.aborted) setResult({ ...identity, data: null,
          error: error.message || 'Không tải được dữ liệu. Vui lòng thử lại.', loading: false });
      } finally {
        running = false;
        if (pending) { pending = false; void refresh(); }
      }
    }
    request.current = refresh;
    void refresh();
    const timer = pollMs > 0 ? setInterval(refresh, pollMs) : null;
    return () => {
      controller.abort();
      request.current = null;
      if (timer !== null) clearInterval(timer);
    };
  }, [accessToken, active, principal, load, pollMs]);
  const connection = useRealtime({ enabled: active, accessToken, events, onEvent: reload, onReady: reload });
  const current = active && result?.accessToken === accessToken && result?.principal === principal && result?.load === load;
  return { data: current ? result.data : null, error: current ? result.error : '',
    loading: current ? result.loading : active || authLoading, reload, connection };
}
