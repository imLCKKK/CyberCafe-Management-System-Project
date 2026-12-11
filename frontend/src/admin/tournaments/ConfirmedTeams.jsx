import React, { useEffect, useState } from 'react';
import { getConfirmedTeams } from '../../shared/tournamentApi';

export function ConfirmedTeams({ tournamentId, version, refreshVersion }) {
  const [page, setPage] = useState(1);
  const [result, setResult] = useState(null);
  const [error, setError] = useState('');
  const [retry, setRetry] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    setError('');
    setResult(null);
    getConfirmedTeams(tournamentId, page, controller.signal).then(data => {
      if (!Array.isArray(data?.items) || !Number.isInteger(data.totalCount) || data.totalCount < 0
        || !data.items.every(team => Array.isArray(team.members))) throw new Error('Dữ liệu đội đã chốt không hợp lệ.');
      if (!controller.signal.aborted) setResult(data);
    }).catch(cause => { if (!controller.signal.aborted) setError(cause.message); });
    return () => controller.abort();
  }, [tournamentId, version, refreshVersion, page, retry]);

  return <section aria-label="Đội đã chốt">
    <h3>Đội đã chốt</h3>
    {error && <p role="alert">{error} <button className="cafe-button" onClick={() => setRetry(n => n + 1)}>Tải lại đội</button></p>}
    {!error && !result && <p role="status">Đang đọc đội đã lưu…</p>}
    {result && <>
      {result.items.length === 0 && <p>Máy chủ chưa trả về đội đã lưu.</p>}
      <div className="admin-team-preview-grid">{result.items.map(team => <article key={team.id} className="admin-team-card">
        <h4>{team.name}</h4>
        <small>{[team.modelSource || 'Chưa rõ phương pháp', team.modelVersion || team.baselineVersion].filter(Boolean).join(' · ')}</small>
        <ul>{team.members.map(member => <li key={member.registrationId}>{member.displayName}<strong>{member.assignedRole || '—'}</strong></li>)}</ul>
      </article>)}</div>
      {result.totalCount > 20 && <div className="admin-actions">
        <button className="cafe-button" disabled={page === 1} onClick={() => setPage(page - 1)}>Trước</button>
        <button className="cafe-button" disabled={page * 20 >= result.totalCount} onClick={() => setPage(page + 1)}>Sau</button>
      </div>}
    </>}
  </section>;
}
