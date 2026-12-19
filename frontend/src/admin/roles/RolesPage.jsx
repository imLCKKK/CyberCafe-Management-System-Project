import React, { useEffect, useRef, useState } from 'react';
import { Plus } from 'lucide-react';
import { apiRequest } from '../../shared/apiClient';
import { AdminPage, Notice, Panel, Table } from '../shared/AdminUI';

export function RolesPage() {
  const [roles, setRoles] = useState(null);
  const [permissions, setPermissions] = useState(null);
  const [editing, setEditing] = useState(undefined);
  const [form, setForm] = useState(null);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);
  const saving = useRef(false);
  const unavailablePermissions = form && permissions
    ? form.permissions.filter((name) => !permissions.some((permission) => permission.name === name))
    : [];

  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      apiRequest('/admin/roles', { signal: controller.signal }),
      apiRequest('/admin/roles/permissions', { signal: controller.signal }),
    ]).then(([nextRoles, nextPermissions]) => {
      if (!controller.signal.aborted) {
        setRoles(nextRoles);
        setPermissions(nextPermissions);
        setError('');
      }
    }).catch((failure) => {
      if (!controller.signal.aborted) setError(failure.message);
    });
    return () => controller.abort();
  }, [reload]);

  function begin(role) {
    setError('');
    setNotice('');
    setEditing(role);
    setForm({ roleName: role?.roleName ?? '', description: role?.description ?? '', permissions: role?.permissions ?? [] });
  }

  async function save(event) {
    event.preventDefault();
    if (saving.current) return;
    saving.current = true;
    setBusy(true);
    setError('');
    try {
      const body = editing
        ? { description: form.description, permissions: form.permissions, expectedVersion: editing.version }
        : form;
      await apiRequest(editing ? `/admin/roles/${editing.roleId}` : '/admin/roles', {
        method: editing ? 'PUT' : 'POST',
        body,
      });
      setEditing(undefined);
      setForm(null);
      setNotice('Đã lưu nhóm quyền. Nhân viên cần đăng nhập lại để nhận quyền mới.');
      setReload((value) => value + 1);
    } catch (failure) {
      setError(failure.message);
    } finally {
      saving.current = false;
      setBusy(false);
    }
  }

  return <AdminPage live title="Nhóm quyền" description="Tạo nhóm nhân viên và chọn các chức năng được phép sử dụng."
    actions={<button className="cafe-button primary" disabled={!roles || !permissions || busy} onClick={() => begin(null)}><Plus size={16}/>Tạo nhóm quyền</button>}>
    <Notice error={error} notice={notice} clear={() => { setError(''); setNotice(''); }}/>
    {error && roles && <button className="cafe-button" disabled={busy} onClick={() => {
      setEditing(undefined); setForm(null); setRoles(null); setPermissions(null); setError('');
      setReload((value) => value + 1);
    }}>Tải lại danh sách</button>}
    <Panel title="Danh sách nhóm quyền" description="Các nhóm mặc định được hệ thống bảo vệ; chỉ nhóm tạo mới được chỉnh sửa.">
      {!roles && !error && <p role="status">Đang tải nhóm quyền…</p>}
      {!roles && error && <button className="cafe-button" onClick={() => setReload((value) => value + 1)}>Thử lại</button>}
      {roles && <Table rows={roles} idKey="roleId" columns={[
        { key: 'roleName', label: 'Nhóm quyền' },
        { key: 'description', label: 'Mô tả', render: (role) => role.description || '—' },
        { key: 'permissions', label: 'Chức năng', render: (role) => `${role.permissions.length} quyền` },
        { key: 'action', label: 'Thao tác', render: (role) => role.isSystem ? 'Mặc định' : <button className="cafe-button" disabled={busy} onClick={() => begin(role)}>Chỉnh sửa</button> },
      ]}/>}
    </Panel>
    {form && permissions && <Panel title={editing ? `Chỉnh sửa: ${editing.roleName}` : 'Tạo nhóm quyền'}
      description="Một số thao tác cần thêm quyền xem liên quan. Các chức năng chưa được triển khai sẽ chưa có tác dụng.">
      <form className="cafe-form admin-form" onSubmit={save}>
        <label>Tên nhóm quyền<input required maxLength={100} value={form.roleName} readOnly={Boolean(editing)}
          onChange={(event) => setForm((current) => ({ ...current, roleName: event.target.value }))}/></label>
        <label>Mô tả<input maxLength={255} value={form.description}
          onChange={(event) => setForm((current) => ({ ...current, description: event.target.value }))}/></label>
        <fieldset className="admin-field-full">
          <legend>Chức năng được cấp</legend>
          {unavailablePermissions.map((name) => <label className="admin-checkbox" key={name}>
            <input type="checkbox" checked onChange={() => setForm((current) => ({
              ...current, permissions: current.permissions.filter((item) => item !== name),
            }))}/>Quyền không còn được phép cấp: {name} (bỏ chọn trước khi lưu)
          </label>)}
          {permissions.map((permission) => <label className="admin-checkbox" key={permission.name}>
            <input type="checkbox" checked={form.permissions.includes(permission.name)} onChange={(event) => setForm((current) => ({
              ...current,
              permissions: event.target.checked
                ? [...current.permissions, permission.name]
                : current.permissions.filter((name) => name !== permission.name),
            }))}/>{permission.description} <small>({permission.name})</small>
          </label>)}
        </fieldset>
        <p className="admin-form-note admin-field-full">Quyền mới được nhận khi đăng nhập lại. Một số nghiệp vụ nhạy cảm kiểm tra quyền hiện tại và có thể thu hồi ngay.</p>
        <div className="cafe-dialog-actions admin-field-full">
          <button type="button" className="cafe-button" disabled={busy} onClick={() => { setEditing(undefined); setForm(null); }}>Hủy</button>
          <button type="submit" className="cafe-button primary" disabled={busy || unavailablePermissions.length > 0}>{busy ? 'Đang lưu…' : 'Lưu nhóm quyền'}</button>
        </div>
      </form>
    </Panel>}
  </AdminPage>;
}
