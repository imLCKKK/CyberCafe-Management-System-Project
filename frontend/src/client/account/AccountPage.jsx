import React, { useCallback, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { Phone, ShieldCheck, UserRound } from 'lucide-react';
import { useAuth } from '../../shared/auth/AuthContext';
import { customerDate, customerStatus, getCustomerProfile, updateOwnCustomerProfile } from '../../shared/customerWalletApi.js';
import { useCustomerQuery } from '../../shared/useCustomerQuery.js';
import { PageHeading } from '../shared/ClientUI';

function EditProfile({ profile, onSaved }) {
  const [fullName, setFullName] = useState(profile.fullName);
  const [email, setEmail] = useState(profile.email ?? '');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const submitting = useRef(false);

  async function submit(event) {
    event.preventDefault();
    if (submitting.current) return;
    submitting.current = true;
    setSaving(true);
    setError('');
    try {
      onSaved(await updateOwnCustomerProfile(profile.customerId, { fullName, email }));
    } catch (failure) {
      setError(failure.message);
    } finally {
      submitting.current = false;
      setSaving(false);
    }
  }

  return <form className="account-edit" onSubmit={submit}>
    <label>Họ và tên<input name="fullName" autoComplete="name" value={fullName}
      onChange={(event) => setFullName(event.target.value)} maxLength={150} required disabled={saving}/></label>
    <label>Email<input name="email" type="email" autoComplete="email" value={email}
      onChange={(event) => setEmail(event.target.value)} maxLength={150} disabled={saving}/></label>
    {error && <p className="home-alert" role="alert">{error}</p>}
    <button className="home-button" type="submit" disabled={saving}>{saving ? 'Đang lưu…' : 'Lưu hồ sơ'}</button>
  </form>;
}

export function AccountPage() {
  const { principal, accessToken, syncCustomerProfile } = useAuth();
  const [savedFor, setSavedFor] = useState(null);
  const load = useCallback((signal) => getCustomerProfile(undefined, signal), []);
  const { data: profile, loading, error, reload } = useCustomerQuery(`own-profile:${principal?.customerId}`, load, principal?.type === 'customer');
  return <div className="cafe-home client-module account-page">
    <PageHeading eyebrow="HỒ SƠ NGƯỜI CHƠI" title={<>Tài khoản của <span>bạn.</span></>} description="Thông tin hồ sơ được lưu cho tài khoản đang đăng nhập.">
      <button className="home-button" disabled={loading} onClick={reload}>Tải lại hồ sơ</button>
    </PageHeading>
    {loading ? <section className="home-panel home-empty" role="status">Đang tải hồ sơ…</section>
      : error ? <section className="home-panel home-empty"><p className="home-alert" role="alert">{error.message}</p><button className="home-button" onClick={reload}>Thử lại</button></section>
        : profile && <section className="home-panel account-profile"><div className="account-avatar"><UserRound size={35}/></div><h2>{profile.fullName}</h2><div className="account-id">ID #{profile.customerId}</div>
          <div className="account-summary-line"><Phone size={15}/><span>{profile.phone}</span></div>
          <div className="account-summary-line"><ShieldCheck size={15}/><span>{customerStatus(profile.status)}</span></div>
          <div className="home-detail-row"><span>Ngày tạo</span><strong>{customerDate(profile.createdAtUtc)}</strong></div>
          <EditProfile key={profile.customerId} profile={profile} onSaved={(saved) => {
            syncCustomerProfile(saved, accessToken);
            setSavedFor(saved.customerId);
            reload();
          }}/>
          {savedFor === profile.customerId && <p role="status">Đã lưu hồ sơ.</p>}
          <Link className="home-button" to="/client/wallet">Xem số dư và lịch sử ví</Link>
        </section>}
  </div>;
}
