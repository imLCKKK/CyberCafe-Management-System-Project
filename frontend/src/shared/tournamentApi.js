import { apiRequest as authenticatedRequest } from './auth/api.js';
import { apiRequest } from './apiClient.js';

export const getTournaments = (audience, signal) =>
  apiRequest(`/${audience}/tournaments`, { signal });

export const getTournament = (audience, tournamentId, signal) =>
  apiRequest(`/${audience}/tournaments/${tournamentId}`, { signal });

export const getTournamentRegistrations = (audience, tournamentId, signal) =>
  apiRequest(`/${audience}/tournaments/${tournamentId}/registrations`, { signal });

export const previewTournamentTeams = (tournamentId, expectedVersion, signal, strategy = 'ML') =>
  apiRequest(`/admin/tournaments/${tournamentId}/teams/preview`, {
    method: 'POST',
    body: { strategy, expectedVersion },
    signal,
  });

export const getConfirmedTeams = (tournamentId, page, signal) =>
  apiRequest(`/admin/tournaments/${tournamentId}/teams?page=${page}&pageSize=20`, { signal });

export function confirmTournamentTeams(tournamentId, plan) {
  // A token identifies exactly one immutable preview. A lost response can be retried with the same key.
  return apiRequest(`/admin/tournaments/${tournamentId}/teams`, {
    method: 'POST', headers: { 'Idempotency-Key': plan.planToken },
    body: { planToken: plan.planToken, expectedVersion: plan.version, teams: plan.teams.map(team => ({
      teamName: team.teamName, members: team.members.map(({ registrationId, assignedRole }) => ({ registrationId, assignedRole })),
    })) },
  });
}

export const getTournamentGames = (audience, signal) =>
  apiRequest(`/${audience}/games`, { signal });

export const getTournamentRanks = (audience, gameId, signal) =>
  apiRequest(`/${audience}/games/${gameId}/ranks`, { signal });

export const createTournament = (request, key) =>
  apiRequest('/admin/tournaments', { method: 'POST', headers: { 'Idempotency-Key': key }, body: request });

export function tournamentCreateKey(employeeId, request, storage = globalThis.localStorage) {
  return tournamentIntentKey('create', employeeId, request, storage);
}

export function tournamentTransitionKey(employeeId, tournamentId, request, storage = globalThis.localStorage) {
  return tournamentIntentKey('transition', employeeId, { tournamentId, ...request }, storage);
}

export async function tournamentCancellationKey(customerId, registrationId, request, storage = globalThis.localStorage) {
  const normalizedId = typeof customerId === 'string' && /^\d+$/.test(customerId)
    ? Number(customerId) : customerId;
  if (!Number.isSafeInteger(normalizedId) || normalizedId <= 0) throw new Error('Không xác định được khách hàng.');
  const fingerprint = await globalThis.crypto.subtle.digest('SHA-256',
    new TextEncoder().encode(JSON.stringify({ registrationId, ...request })));
  const digest = Array.from(new Uint8Array(fingerprint), (byte) => byte.toString(16).padStart(2, '0')).join('');
  const storageKey = `cybermanagement.tournament-cancel-registration.v1:${normalizedId}:${digest}`;
  let key;
  try {
    key = storage.getItem(storageKey);
    if (!key) {
      key = Array.from(globalThis.crypto.getRandomValues(new Uint8Array(16)),
        (byte) => byte.toString(16).padStart(2, '0')).join('');
      storage.setItem(storageKey, key);
    }
  } catch {
    throw new Error('Không thể lưu khóa gửi lại. Chưa gửi yêu cầu.');
  }
  return { key, storageKey };
}

function tournamentIntentKey(operation, employeeId, request, storage) {
  const normalizedId = typeof employeeId === 'string' && /^\d+$/.test(employeeId)
    ? Number(employeeId) : employeeId;
  if (!Number.isSafeInteger(normalizedId) || normalizedId <= 0) throw new Error(
    operation === 'cancel-registration' ? 'Không xác định được khách hàng.' : 'Không xác định được nhân viên tạo giải.');
  const storageKey = `cybermanagement.tournament-${operation}.v1:${normalizedId}:${JSON.stringify(request)}`;
  let key;
  try {
    key = storage.getItem(storageKey);
    if (!key) {
      key = Array.from(globalThis.crypto.getRandomValues(new Uint8Array(16)),
        (byte) => byte.toString(16).padStart(2, '0')).join('');
      storage.setItem(storageKey, key);
    }
  } catch {
    throw new Error('Không thể lưu khóa gửi lại. Chưa gửi yêu cầu.');
  }
  return { key, storageKey };
}

export function clearTournamentCreateKey(intent, storage = globalThis.localStorage) {
  if (storage.getItem(intent.storageKey) === intent.key) storage.removeItem(intent.storageKey);
}

export const updateTournament = (tournamentId, request) =>
  apiRequest(`/admin/tournaments/${tournamentId}`, { method: 'PUT', body: request });

export const transitionTournament = (tournamentId, request, key) =>
  apiRequest(`/admin/tournaments/${tournamentId}/transitions`, {
    method: 'POST', headers: { 'Idempotency-Key': key }, body: request,
  });

export const registerTournament = (tournamentId, request) =>
  apiRequest(`/client/tournaments/${tournamentId}/registrations`, {
    method: 'POST', body: request,
  });

export const cancelTournamentRegistration = (registrationId, request, key) =>
  apiRequest(`/client/registrations/${registrationId}/cancel`, {
    method: 'POST', headers: { 'Idempotency-Key': key }, body: request,
  });

export async function refreshRegistrationStats(audience, tournamentId, registrationId, signal) {
  const saved = await authenticatedRequest(`/${audience}/tournaments/${tournamentId}/registrations/${registrationId}/opgg/refresh`, {
    method: 'POST', body: '{}', signal,
  });
  if (!saved?.stats || saved.stats.source !== 'opgg' || !saved.provenance)
    throw new Error('Máy chủ chưa trả về bản thống kê OP.GG đã lưu.');
  return saved;
}
