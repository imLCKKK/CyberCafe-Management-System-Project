import React, { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ArrowUpRight, Clock3, Gamepad2, Plus, Trophy, Users, Utensils, Zap } from 'lucide-react';
import { Empty, FoodArt } from '../shared/ClientUI';
import { dateTime, money } from '../shared/demoModel';
import { useAuth } from '../../shared/auth/AuthContext';
import { getCatalog } from '../../shared/catalog/catalogApi';
import { getTournaments, getTournamentRegistrations } from '../../shared/tournamentApi';
import { useRealtimeQuery } from '../../shared/realtime/useRealtimeQuery';
import { useSessionHome } from './useSessionHome';
import { HomeSessionPanels } from './HomeSessionPanels';
import { HomeActivities } from './HomeActivities';
import './home.css';

const loadMenu = signal => getCatalog(false, signal);

async function loadTournament(signal) {
  const rows = await getTournaments('client', signal);
  if (!Array.isArray(rows) || rows.some(row => !row || !Number.isSafeInteger(row.id)
    || typeof row.name !== 'string' || !Number.isFinite(Date.parse(row.startTimeUtc)))) {
    throw new Error('Dữ liệu giải đấu từ máy chủ không hợp lệ.');
  }
  const upcoming = rows.filter(row => Date.parse(row.startTimeUtc) > Date.now())
    .sort((a, b) => Date.parse(a.startTimeUtc) - Date.parse(b.startTimeUtc));
  const tournament = upcoming.find(row => row.status === 'RegistrationOpen') || upcoming[0];
  if (!tournament) return { tournament: null, registered: false };

  const participants = await getTournamentRegistrations('client', tournament.id, signal);
  if (!Array.isArray(participants)) throw new Error('Dữ liệu đăng ký giải từ máy chủ không hợp lệ.');
  return { tournament, registered: participants.some(row => row.isCurrentCustomer && row.status !== 'Cancelled') };
}

export default function HomePage() {
  const navigate = useNavigate();
  const { principal } = useAuth();
  const home = useSessionHome();
  const catalog = useRealtimeQuery(loadMenu, { events: ['MenuChanged'], pollMs: 30000 });
  const featured = useRealtimeQuery(loadTournament, {
    events: ['TournamentChanged', 'RegistrationChanged'],
  });
  const [now, setNow] = useState(() => new Date());
  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 30000);
    return () => clearInterval(timer);
  }, []);
  const firstName = principal?.fullName?.trim().split(/\s+/).slice(-2).join(' ') || 'bạn';
  const food = catalog.data?.products.filter(product => product.is_active && product.stock_quantity > 0).slice(0, 3);
  const { tournament, registered } = featured.data || {};
  const registrationOpen = tournament?.status === 'RegistrationOpen'
    && now >= new Date(tournament.registrationStartUtc) && now < new Date(tournament.registrationEndUtc);

  function goToOrdering(product) {
    navigate('/client/ordering', { state: {
      openCart: Boolean(product), initialCartItems: product ? [{ ProductId: product.id, Quantity: 1 }] : [],
    } });
  }

  return <div className="cafe-home">
    <div className="home-heading"><div><h1>Chào {firstName}</h1><p>Xem phiên chơi, số dư ví và hoạt động gần đây.</p></div>
      <button className="home-button" onClick={() => goToOrdering()}><Utensils size={16}/> Xem thực đơn</button>
    </div>
    <div className="home-dashboard-grid">
      <HomeSessionPanels home={home} now={now} navigate={navigate}/>
      <section className="home-food-section" aria-labelledby="food-title">
        <div className="home-section-heading"><h2 id="food-title">Thực đơn</h2>
        </div>
        {catalog.loading ? <p role="status">Đang tải thực đơn…</p>
          : catalog.error ? <div className="home-alert" role="alert">{catalog.error}
            <button className="home-button" onClick={catalog.reload}>Thử lại thực đơn</button></div>
          : !food?.length ? <Empty title="Hiện chưa có món còn hàng"/>
          : <div className="home-food-grid">{food.map(product => <article className="home-food-card" key={product.id}>
            <FoodArt product={product}/><div className="home-food-body">
              <span className="home-food-category">{catalog.data.product_categories.find(row => row.id === product.category_id)?.name}</span>
              <h3>{product.name}</h3><div className="home-food-bottom"><strong>{money(product.current_price)}</strong>
                <button className="home-add" aria-label={`Thêm ${product.name} vào giỏ`} onClick={() => goToOrdering(product)}><Plus size={18}/></button>
              </div>
            </div>
          </article>)}</div>}
      </section>
      <section className="home-panel home-tournament" aria-labelledby="tournament-title">
        <Trophy className="home-trophy-art" size={145} strokeWidth={.7} aria-hidden="true"/>
        <div className="home-tournament-content">
          <h2 id="tournament-title">{tournament?.name || 'Giải đấu sắp tới'}</h2>
          {featured.loading ? <p role="status">Đang tải giải đấu…</p>
            : featured.error ? <div className="home-alert" role="alert">{featured.error}
              <button className="home-button" onClick={featured.reload}>Thử lại giải đấu</button></div>
            : tournament ? <>
              {registered ? <span className="home-badge"><i/>Bạn đã đăng ký</span>
                : <span className="home-badge"><i/>{registrationOpen ? 'Đang mở đăng ký'
                  : now < new Date(tournament.registrationStartUtc) ? 'Sắp mở đăng ký' : 'Đã đóng đăng ký'}</span>}
              <p><Gamepad2 size={15}/> {tournament.gameName} <span>·</span><Users size={15}/> Đội {tournament.teamSize} người</p>
              <p><Clock3 size={15}/>{dateTime(tournament.startTimeUtc)}</p>
              <div className="home-tournament-fee">{tournament.entryFee === 0 ? 'Miễn phí tham gia' : <>{money(tournament.entryFee)}<span> / người chơi</span></>}</div>
              <button className="home-button tournament" onClick={() => navigate(`/client/tournaments?tournament=${tournament.id}`)}>
                {registered ? 'Xem đăng ký của bạn' : 'Xem giải đấu'}<ArrowUpRight size={16}/>
              </button>
            </> : <p>Chưa có giải đấu sắp tới.</p>}
        </div>
      </section>
    </div>
    <HomeActivities navigate={navigate}/>
    <footer className="home-footer"><span><Zap size={13}/> NEXORA CYBER</span><time dateTime={now.toISOString()}>{dateTime(now)}</time></footer>
  </div>;
}
