import { getSessionHome } from '../../shared/sessionApi';
import { useRealtimeQuery } from '../../shared/realtime/useRealtimeQuery';

export function useSessionHome() {
  const state = useRealtimeQuery(getSessionHome, {
    events: ['SessionChanged', 'WalletChanged'], pollMs: 30000,
  });
  return { ...state, ...state.data };
}
