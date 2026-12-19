import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Plus, Trophy, Users } from 'lucide-react';
import { useAuth } from '../../shared/auth/AuthContext';
import { getAccessToken, expireSession } from '../../shared/auth/api';
import { useRealtime } from '../../shared/realtime/useRealtime';
import {
  clearTournamentCreateKey, createTournament, getTournamentGames, getTournamentRegistrations, getTournaments,
  confirmTournamentTeams, previewTournamentTeams, tournamentCreateKey, tournamentTransitionKey, transitionTournament, updateTournament,
} from '../../shared/tournamentApi';
import { RegistrationStats } from '../../shared/RegistrationStats';
import { ConfirmedTeams } from './ConfirmedTeams';
import { AdminPage, DetailDialog, Filter, FormDialog, Notice, Panel, Row, Status, Table, Toolbar, StatCard } from '../shared/AdminUI';
import { dateTime, matches, money } from '../shared/adminModel';

const hourOffset = 7 * 60 * 60 * 1000;
const inputDate = (value) => new Date(Date.parse(value) + hourOffset).toISOString().slice(0, 16);
const utcDate = (value) => new Date(`${value}:00+07:00`).toISOString();
const eventNames = ['TournamentChanged', 'RegistrationChanged'];

export function TournamentsPage() {
  const { principal, loading: authLoading, accessToken } = useAuth();
  const [tournaments, setTournaments] = useState([]);
  const [games, setGames] = useState([]);
  const [registrations, setRegistrations] = useState([]);
  const [query, setQuery] = useState('');
  const [status, setStatus] = useState('all');
  const [editing, setEditing] = useState(undefined);
  const [selectedId, setSelectedId] = useState(null);
  const [teamPreview, setTeamPreview] = useState(null);
  const [teamPreviewError, setTeamPreviewError] = useState(null);
  const [teamPreviewLoading, setTeamPreviewLoading] = useState(false);
  const [teamPreviewLocked, setTeamPreviewLocked] = useState(false);
  const [notice, setNotice] = useState('');
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [refreshVersion, setRefreshVersion] = useState(0);
  const [previewRefreshVersion, setPreviewRefreshVersion] = useState(0);
  const teamPreviewRequest = useRef(0);
  const selected = tournaments.find((row) => row.id === selectedId);
  const previewWarnings = (teamPreview?.warnings ?? []).filter((warning) => warning !== 'SYNTHETIC_TRAINING_DATA');

  const reload = useCallback((entityId) => {
    setRefreshVersion((version) => version + 1);
    if (entityId == null || String(entityId) === String(selectedId)) {
      setPreviewRefreshVersion((version) => version + 1);
    }
  }, [selectedId]);
  const connectionStatus = useRealtime({
    enabled: principal?.type === 'employee' && principal.permissions?.includes('tournament.view'),
    accessToken,
    events: eventNames,
    onEvent: (_name, event) => reload(event?.entityId),
    onReady: reload,
    onAuthFailure: (code) => {
      if (getAccessToken() !== accessToken) return;
      if (code === 401) expireSession({ accessToken, accountType: 'employee' });
      else reload();
    },
  });

  useEffect(() => {
    if (authLoading) return undefined;
    const controller = new AbortController();
    setLoading(true);
    setError('');
    Promise.all([getTournaments('admin', controller.signal), getTournamentGames('admin', controller.signal)])
      .then(([rows, availableGames]) => {
        setTournaments(rows);
        setGames(availableGames);
        setSelectedId((current) => current && rows.some((row) => row.id === current) ? current : null);
      })
      .catch((cause) => { if (!controller.signal.aborted) setError(cause.message); })
      .finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, [accessToken, authLoading, principal, refreshVersion]);

  useEffect(() => {
    setRegistrations([]);
    setTeamPreviewLocked(false);
    setTeamPreviewError(null);
  }, [accessToken, selectedId]);

  useEffect(() => {
    teamPreviewRequest.current += 1;
    setTeamPreview(null);
    setTeamPreviewLoading(false);
  }, [accessToken, selectedId, previewRefreshVersion, selected?.version, selected?.status]);

  useEffect(() => {
    if (!selectedId) return undefined;
    const controller = new AbortController();
    getTournamentRegistrations('admin', selectedId, controller.signal)
      .then((rows) => { if (!controller.signal.aborted) setRegistrations(rows); })
      .catch((cause) => { if (!controller.signal.aborted) setError(cause.message); });
    return () => controller.abort();
  }, [accessToken, selectedId, refreshVersion]);

  const filtered = useMemo(() => tournaments.filter((row) =>
    matches(query, row.name, row.id) && (status === 'all' || row.status === status)), [tournaments, query, status]);
  const canManage = principal?.permissions?.includes('tournament.manage') === true;
  const canAssignTeams = principal?.permissions?.includes('team.assign') === true;
  const fields = [
    { name: 'gameId', label: 'Trò chơi', options: games.filter((game) => game.isActive).map((game) => [game.gameId, game.gameName]) },
    { name: 'name', label: 'Tên giải đấu', maxLength: 150 },
    { name: 'registrationStartUtc', label: 'Mở đăng ký (giờ Việt Nam)', type: 'datetime-local' },
    { name: 'registrationEndUtc', label: 'Đóng đăng ký (giờ Việt Nam)', type: 'datetime-local' },
    { name: 'startTimeUtc', label: 'Bắt đầu thi đấu (giờ Việt Nam)', type: 'datetime-local' },
    { name: 'entryFee', label: 'Lệ phí mỗi người (VND)', type: 'number', min: 0, max: 999999999, step: 1 },
  ];
  const initial = editing
    ? {
      gameId: String(editing.gameId), name: editing.name,
      registrationStartUtc: inputDate(editing.registrationStartUtc),
      registrationEndUtc: inputDate(editing.registrationEndUtc),
      startTimeUtc: inputDate(editing.startTimeUtc), entryFee: String(editing.entryFee),
    }
    : {
      gameId: String(games.find((game) => game.isActive)?.gameId || ''),
      name: '',
      registrationStartUtc: inputDate(new Date().toISOString()),
      registrationEndUtc: inputDate(new Date(Date.now() + 86400000).toISOString()),
      startTimeUtc: inputDate(new Date(Date.now() + 2 * 86400000).toISOString()),
      entryFee: '0',
    };

  async function save(form) {
    const payload = {
      gameId: Number(form.gameId),
      name: form.name,
      registrationStartUtc: utcDate(form.registrationStartUtc),
      registrationEndUtc: utcDate(form.registrationEndUtc),
      startTimeUtc: utcDate(form.startTimeUtc),
      entryFee: Number(form.entryFee),
    };
    if (editing) await updateTournament(editing.id, { ...payload, expectedVersion: editing.version });
    else {
      const intent = tournamentCreateKey(principal?.employeeId, payload);
      await createTournament(payload, intent.key);
      clearTournamentCreateKey(intent);
    }
    setNotice(editing ? 'Đã cập nhật giải đấu.' : 'Đã tạo giải đấu ở trạng thái bản nháp.');
    reload();
  }

  async function changeStatus(tournament, toStatus) {
    try {
      const request = { toStatus, expectedVersion: tournament.version };
      const intent = tournamentTransitionKey(principal?.employeeId, tournament.id, request);
      await transitionTournament(tournament.id, request, intent.key);
      clearTournamentCreateKey(intent);
      setNotice('Đã xử lý yêu cầu chuyển trạng thái. Danh sách sẽ được cập nhật.');
      setError('');
      reload();
    } catch (cause) { setError(cause.message); }
  }

  async function requestTeamPreview(strategy = 'ML') {
    if (!selected || !canAssignTeams || selected.status !== 'RegistrationClosed') return;
    const requestId = ++teamPreviewRequest.current;
    const expectedVersion = selected.version;
    setTeamPreview(null);
    setTeamPreviewError(null);
    setTeamPreviewLoading(true);
    try {
      const result = await previewTournamentTeams(selected.id, expectedVersion, undefined, strategy);
      if (teamPreviewRequest.current !== requestId) return;
      if (result.planToken === null) {
        setTeamPreviewLocked(true);
        reload();
        return;
      }
      if (result.version !== expectedVersion) {
        setTeamPreviewError(new Error('Phiên bản giải đã thay đổi. Hãy tải lại trước khi xem đề xuất.'));
        reload();
        return;
      }
      setTeamPreview(result);
    } catch (cause) {
      if (teamPreviewRequest.current !== requestId) return;
      setTeamPreviewError(cause);
      if (cause.code === 'TeamsAlreadyFormed') setTeamPreviewLocked(true);
      if (cause.code === 'TeamsAlreadyFormed' || cause.code === 'VersionConflict') reload();
    } finally {
      if (teamPreviewRequest.current === requestId) setTeamPreviewLoading(false);
    }
  }

  async function confirmPreview() {
    if (!teamPreview?.planToken || teamPreviewLoading || teamPreviewLocked || selected.status !== 'RegistrationClosed') return;
    const requestId = ++teamPreviewRequest.current;
    setTeamPreviewLoading(true);
    setTeamPreviewError(null);
    try {
      const saved = await confirmTournamentTeams(selected.id, teamPreview);
      if (teamPreviewRequest.current !== requestId) return;
      if (!Array.isArray(saved?.items) || !saved.items.length) throw new Error('Chưa nhận được danh sách đội đã lưu. Hãy kiểm tra lại.');
      setTeamPreview(null);
      setTeamPreviewLocked(true);
      setNotice('Máy chủ đã xác nhận và lưu đội.');
      reload();
    } catch (cause) {
      if (teamPreviewRequest.current !== requestId) return;
      setTeamPreviewError(cause);
      if (cause.code === 'TeamsAlreadyFormed') setTeamPreviewLocked(true);
      if (['TeamsAlreadyFormed', 'VersionConflict', 'InvalidPlanToken', 'TeamPlanInvalid', 'STATS_STALE'].includes(cause.code)) reload();
    } finally {
      if (teamPreviewRequest.current === requestId) setTeamPreviewLoading(false);
    }
  }

  function teamPreviewErrorText(cause) {
    const reasons = {
      STATS_UNAVAILABLE: 'Thiếu hoặc không hợp lệ dữ liệu OP.GG',
      STATS_STALE: 'Dữ liệu OP.GG đã quá hạn',
      STATS_SCOPE_MISMATCH: 'Dữ liệu không thuộc scope model hỗ trợ',
      MODEL_UNAVAILABLE: 'Model ML chưa sẵn sàng',
      TeamsAlreadyFormed: 'Giải đã chốt đội; không thể tạo đề xuất mới',
      VersionConflict: 'Phiên bản giải đã thay đổi',
      TeamSizeMismatch: 'Số người đăng ký chưa đủ để chia đội',
      TeamPlanInvalid: 'Dữ liệu đăng ký hoặc snapshot chưa hợp lệ',
      ROLE_CONSTRAINT_UNSATISFIABLE: 'Danh sách vai trò không thể chia thành hai đội hợp lệ',
      UNSUPPORTED_GAME_OR_SIZE: 'ML hiện chỉ hỗ trợ VALORANT với 10 người',
    };
    const reason = reasons[cause.code] || 'Không thể xử lý yêu cầu chia đội';
    return `${reason}${cause.code ? ` (${cause.code})` : ''}: ${cause.message}`;
  }

  const statusOptions = [
    ['all', 'Tất cả trạng thái'], ['Draft', 'Bản nháp'],
    ['RegistrationOpen', 'Mở đăng ký'], ['RegistrationClosed', 'Đóng đăng ký'],
    ['TeamsAssigned', 'Đã chia đội'], ['InProgress', 'Đang thi đấu'], ['Completed', 'Hoàn tất'],
  ];
  const openCount = tournaments.filter((row) => row.status === 'RegistrationOpen').length;
  const registrationCount = tournaments.reduce((sum, row) => sum + row.registeredCount, 0);

  return <AdminPage live title="Quản lý giải đấu" description="Quản lý giải và danh sách đăng ký từ dữ liệu máy chủ." actions={canManage && <button className="cafe-button primary" onClick={() => setEditing(null)}><Plus size={16}/>Tạo giải đấu</button>}>
    <Notice notice={notice} error={error} clear={() => { setNotice(''); setError(''); }}/>
    <div className="cafe-stats">
      <StatCard label="Tổng giải đấu" value={tournaments.length} icon={Trophy}/>
      <StatCard label="Mở đăng ký" value={openCount} icon={Trophy}/>
      <StatCard label="Lượt đăng ký" value={registrationCount} icon={Users}/>
    </div>
    <Panel title="Danh sách giải đấu" description={connectionStatus === 'connected' ? 'Đồng bộ realtime đang hoạt động.' : 'Danh sách được đọc trực tiếp từ SQL.'}>
      <Toolbar query={query} onQuery={setQuery} placeholder="Tìm tên hoặc mã giải đấu…" onReset={() => { setQuery(''); setStatus('all'); }}>
        <Filter label="Trạng thái giải" value={status} onChange={setStatus} options={statusOptions}/>
      </Toolbar>
      {loading && <p role="status">Đang tải giải đấu…</p>}
      <Table rows={filtered} idKey="id" resetKey={query + status} columns={[
        { key: 'name', label: 'Giải đấu', sortValue: (row) => row.name, render: (row) => <><button className="admin-link" onClick={() => setSelectedId(row.id)}>{row.name}</button><small>#{row.id} · {row.gameName} · {row.entryFee === 0 ? 'Miễn phí' : `${money(row.entryFee)} / người`}</small></> },
        { key: 'time', label: 'Lịch đăng ký / Thi đấu', render: (row) => <>{dateTime(row.registrationEndUtc)}<small>Thi đấu: {dateTime(row.startTimeUtc)}</small></> },
        { key: 'count', label: 'Đăng ký', render: (row) => `${row.registeredCount} người` },
        { key: 'status', label: 'Trạng thái', render: (row) => <Status value={row.status}/> },
        { key: 'actions', label: '', render: (row) => <div className="admin-actions"><button className="cafe-button" onClick={() => setSelectedId(row.id)}>Quản lý</button>{canManage && ['Draft', 'RegistrationOpen', 'RegistrationClosed'].includes(row.status) && <button className="cafe-button" onClick={() => setEditing(row)}>Sửa</button>}</div> },
      ]}/>
    </Panel>
    {editing !== undefined && <FormDialog
      title={editing ? 'Chỉnh sửa giải đấu' : 'Tạo giải đấu'}
      fields={fields} initial={initial}
      description="Giải mới ở trạng thái bản nháp. Phí được nhập theo VND nguyên và thanh toán bằng ví."
      onClose={() => setEditing(undefined)}
      onSave={save}/>}
    {selected && <DetailDialog title={selected.name} onClose={() => setSelectedId(null)}>
      <Notice notice={notice} error={error} clear={() => { setNotice(''); setError(''); }}/>
      <Row label="Trạng thái"><Status value={selected.status}/></Row>
      <Row label="Trò chơi">{selected.gameName} · đội {selected.teamSize} người</Row>
      <Row label="Lệ phí">{selected.entryFee === 0 ? 'Miễn phí' : `${money(selected.entryFee)} / người`}</Row>
      <Row label="Mở / đóng đăng ký">{dateTime(selected.registrationStartUtc)} → {dateTime(selected.registrationEndUtc)}</Row>
      <Row label="Thi đấu">{dateTime(selected.startTimeUtc)}</Row>
      <div className="admin-actions" style={{ marginTop: 18 }}>
        {canManage && selected.status === 'Draft' && <button className="cafe-button primary" onClick={() => void changeStatus(selected, 'RegistrationOpen')}>Mở đăng ký</button>}
        {canManage && selected.status === 'RegistrationOpen' && <button className="cafe-button" onClick={() => void changeStatus(selected, 'RegistrationClosed')}>Đóng đăng ký</button>}
        {canManage && selected.status === 'RegistrationClosed' && Date.parse(selected.registrationEndUtc) > Date.now()
          && <button className="cafe-button primary" onClick={() => void changeStatus(selected, 'RegistrationOpen')}>Mở lại đăng ký</button>}
        {canManage && selected.status === 'TeamsAssigned' && <button className="cafe-button primary" onClick={() => void changeStatus(selected, 'InProgress')}>Bắt đầu thi đấu</button>}
        {canManage && selected.status === 'InProgress' && <button className="cafe-button primary" onClick={() => void changeStatus(selected, 'Completed')}>Kết thúc giải</button>}
      </div>
      <h3 className="admin-section-title">Người tham gia ({registrations.length})</h3>
      {canAssignTeams && selected.status === 'RegistrationClosed' && !teamPreviewLocked && <div className="admin-team-preview-actions">
        <p>Máy chủ tự lấy toàn bộ đăng ký hợp lệ và snapshot OP.GG đã lưu; thao tác này chỉ xem trước, không lưu hoặc thay đổi đội.</p>
        <button className="cafe-button primary" disabled={teamPreviewLoading} onClick={() => void requestTeamPreview()}>
          {teamPreviewLoading ? 'Đang suy luận…' : teamPreview ? 'Đề xuất lại' : 'Đề xuất đội ML'}
        </button>
        <button className="cafe-button" disabled={teamPreviewLoading} onClick={() => void requestTeamPreview('Balanced')}>
          Dự phòng theo hạng
        </button>
      </div>}
      {canAssignTeams && (selected.status === 'TeamsAssigned' || teamPreviewLocked) && <p className="admin-team-preview-locked" role="status">
        Giải đã chốt đội. Đề xuất ML bị khóa để không làm thay đổi đội đã lưu.
      </p>}
      {(['TeamsAssigned', 'InProgress', 'Completed'].includes(selected.status) || teamPreviewLocked) && <ConfirmedTeams key={selected.id} tournamentId={selected.id} version={selected.version} refreshVersion={previewRefreshVersion}/>}
      {teamPreviewError && <div className="admin-team-preview-error" role="alert">{teamPreviewErrorText(teamPreviewError)}</div>}
      {teamPreview && !teamPreviewLocked && teamPreview.version === selected.version && selected.status === 'RegistrationClosed' && <section className="admin-team-preview" aria-label="Đề xuất chia đội">
        <div className="admin-team-preview-heading">
          <div><h3>{teamPreview.modelSource === 'Balanced' ? 'Đề xuất dự phòng theo hạng' : 'Đề xuất đội ML'}</h3><p>Chỉ là bản xem trước; chưa xác nhận hoặc lưu đội.</p></div>
          <strong>{teamPreview.modelSource} · {teamPreview.modelVersion || teamPreview.baselineVersion}</strong>
        </div>
        <button className="cafe-button primary" disabled={teamPreviewLoading} onClick={confirmPreview}>Xác nhận và lưu đội</button>
        <div className="admin-team-preview-quality">
          <span>Xác suất thắng dự đoán (A): <strong>{teamPreview.quality.predictedWinProbabilityA == null
            ? 'Chưa có' : `${(teamPreview.quality.predictedWinProbabilityA * 100).toLocaleString('vi-VN', { maximumFractionDigits: 2 })}%`}</strong></span>
          <span>Chênh lệch dự đoán: <strong>{teamPreview.quality.predictedImbalance == null
            ? 'Chưa có' : teamPreview.quality.predictedImbalance.toLocaleString('vi-VN', { maximumFractionDigits: 4 })}</strong></span>
          {previewWarnings.length > 0 && <span>Cảnh báo: <strong>{previewWarnings.join(', ')}</strong></span>}
        </div>
        <div className="admin-team-preview-grid">
          {teamPreview.teams.map((team) => <article className="admin-team-card" key={team.teamName}>
            <h4>{team.teamName} · {team.members.length} người</h4>
            <ul>{team.members.map((member) => <li key={member.registrationId}>
              <span>{member.customerName}<small>{member.rankName}</small></span>
              <strong>{member.assignedRole}</strong>
            </li>)}</ul>
          </article>)}
        </div>
      </section>}
      <Table rows={registrations} idKey="id" columns={[
        { key: 'customerName', label: 'Người chơi' },
        { key: 'riotId', label: 'Riot ID' },
        { key: 'rankName', label: 'Hạng đăng ký' },
        { key: 'opgg', label: 'Rank OP.GG', render: (row) => <><strong>{row.opggSnapshot?.stats.rank?.label || '—'}</strong>
          <RegistrationStats key={row.id} audience="admin" tournamentId={selected.id} registrationId={row.id} snapshot={row.opggSnapshot}
            canRefresh={canManage && !!row.riotId && selected.gameName.trim().toLowerCase() === 'valorant' && ['RegistrationOpen', 'RegistrationClosed'].includes(selected.status)}
            onSaved={(saved) => {
              setRegistrations((rows) => rows.map((item) => item.id === row.id ? { ...item, opggSnapshot: saved } : item));
              reload();
            }}/></> },
        { key: 'preferredRole', label: 'Vai trò' },
        { key: 'status', label: 'Trạng thái', render: (row) => <Status value={row.status}/> },
        { key: 'registeredAtUtc', label: 'Thời gian', render: (row) => dateTime(row.registeredAtUtc) },
      ]}/>
    </DetailDialog>}
  </AdminPage>;
}
