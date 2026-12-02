import React, { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { ArrowLeft, ArrowUpRight, Check, Dices, RotateCw, Sparkles } from 'lucide-react';
import { FoodArt } from '../../shared/food/FoodArt';
import { money } from '../shared/demoModel';
import { pickWeightedProduct, remainingStock } from './recommendation';
import SuggestionResultDialog from './SuggestionResultDialog';

const SPIN_DURATION = 4200;
// The spin ends on the transition event; this timer is the safety net for a
// dropped transition (unmount, hidden tab, reduced motion) so the wheel never sticks.
const SPIN_FALLBACK = SPIN_DURATION + 1200;
const WINNER_INDEX = 27;

function prefersReducedMotion() {
  return typeof window !== 'undefined' && Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches);
}

export function TodaySuggestionTeaser({ db, onOpen }) {
  const available = db.products.filter((product) => product.is_active !== false && remainingStock(db, product) > 0);
  const showcase = available.slice(0, 3);
  return <button type="button" className="today-teaser" onClick={onOpen} aria-label="Hôm nay ăn gì? Khám phá vòng quay gợi ý món">
    <span className="today-teaser-copy"><span className="today-eyebrow"><Sparkles size={13}/> CHƯA BIẾT CHỌN MÓN NÀO?</span><span className="today-teaser-title">Hôm nay <em>ăn gì?</em></span><span className="today-teaser-description">Một vòng quay, một món ngon.<br/>Để NEXORA chọn giúp bạn nhé!</span><span className="today-teaser-cta">Khám phá ngay <ArrowUpRight size={18}/></span></span>
    <span className="today-teaser-art" aria-hidden="true"><span className="today-teaser-orbit"/>{showcase.map((product, index) => <span className={`today-teaser-food today-teaser-food-${index}`} key={product.id}><FoodArt product={product} inline/><small>{product.name}</small></span>)}<span className="today-teaser-dice"><Dices size={23}/></span><span className="today-teaser-hint"><Sparkles size={11}/> Khám phá món mới</span></span>
  </button>;
}

export default function TodaySuggestion({ db, category, onCategoryChange, cart, onAdd, onBack }) {
  const [sequence, setSequence] = useState([]);
  const [winnerId, setWinnerId] = useState(null);
  const [phase, setPhase] = useState('ready');
  const [resultOpen, setResultOpen] = useState(false);
  const viewportRef = useRef(null);
  const trackRef = useRef(null);
  const frameRef = useRef(null);
  const timerRef = useRef(null);
  const spinning = useRef(false);
  const alive = useRef(true);

  const available = db.products.filter((product) =>
    product.is_active !== false && (category === 'all' || product.category_id === category) && remainingStock(db, product) > 0
  );
  const winner = phase === 'done' ? db.products.find((product) => product.id === winnerId) : null;
  const visible = sequence.length ? sequence : available;
  const emptyState = available.length === 0;

  // React StrictMode mounts, unmounts and remounts effects in development, so the
  // liveness flag is set on every mount and only cleared when the component goes away.
  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
      if (frameRef.current) cancelAnimationFrame(frameRef.current);
      if (timerRef.current) clearTimeout(timerRef.current);
    };
  }, []);

  const clearTimer = useCallback(() => {
    if (timerRef.current) { clearTimeout(timerRef.current); timerRef.current = null; }
  }, []);

  const reset = useCallback(() => {
    clearTimer();
    if (frameRef.current) { cancelAnimationFrame(frameRef.current); frameRef.current = null; }
    setSequence([]);
    setWinnerId(null);
    setPhase('ready');
    setResultOpen(false);
    if (trackRef.current) {
      trackRef.current.style.transition = 'none';
      trackRef.current.style.transform = 'translateX(0px)';
    }
  }, [clearTimer]);

  // A different category starts a fresh wheel; an unmounted or hidden tab stops the animation.
  useLayoutEffect(() => { reset(); }, [category, reset]);
  useEffect(() => {
    const onVisibility = () => { if (document.hidden) reset(); };
    document.addEventListener('visibilitychange', onVisibility);
    return () => document.removeEventListener('visibilitychange', onVisibility);
  }, [reset]);

  // The winner must sit exactly in the focus window; realign on resize and on phase change.
  useLayoutEffect(() => {
    const viewport = viewportRef.current;
    const track = trackRef.current;
    if (!viewport || !track || !sequence.length) return undefined;
    const winningCard = track.children[sequence.length === 1 ? 0 : WINNER_INDEX];
    if (!winningCard) return undefined;
    const alignWinner = () => {
      const distance = winningCard.offsetLeft + winningCard.offsetWidth / 2 - viewport.clientWidth / 2;
      track.style.transform = `translateX(${-distance}px)`;
    };
    if (phase === 'done') {
      track.style.transition = 'none';
      alignWinner();
      const observer = new ResizeObserver(alignWinner);
      observer.observe(viewport);
      observer.observe(track);
      return () => observer.disconnect();
    }
    if (phase !== 'spinning') return undefined;
    track.style.transition = 'none';
    track.style.transform = 'translateX(0px)';
    // Let the reset paint before starting the long, gradually slowing slide.
    frameRef.current = requestAnimationFrame(() => {
      frameRef.current = requestAnimationFrame(() => {
        if (!alive.current) return;
        track.style.transition = `transform ${SPIN_DURATION}ms cubic-bezier(.12,.72,.12,1)`;
        alignWinner();
      });
    });
    return () => { if (frameRef.current) cancelAnimationFrame(frameRef.current); };
  }, [phase, sequence]);

  const finish = useCallback((selectedId) => {
    if (!alive.current) return;
    spinning.current = false;
    clearTimer();
    setPhase('done');
    setResultOpen(true);
    setWinnerId(selectedId);
  }, [clearTimer]);

  function spin() {
    if (spinning.current || phase === 'spinning') return;
    const selected = pickWeightedProduct(db, category);
    if (!selected) return;
    spinning.current = true;
    setWinnerId(selected.id);
    setResultOpen(false);
    clearTimer();
    // A single dish has nothing to choose between: show it right away.
    if (available.length <= 1 || prefersReducedMotion()) {
      setSequence([selected]);
      finish(selected.id);
      return;
    }
    setSequence([
      ...Array.from({ length: WINNER_INDEX }, (_, index) => available[index % available.length]),
      selected,
      ...Array.from({ length: 5 }, (_, index) => available[(index + 2) % available.length]),
    ]);
    setPhase('spinning');
    // The transition event is the normal end; this guard keeps the wheel usable
    // when the browser drops the transition or the component is hidden mid-spin.
    timerRef.current = setTimeout(() => {
      const still = db.products.find((product) => product.id === selected.id && remainingStock(db, product) > 0);
      if (!still) { reset(); return; }
      finish(selected.id);
    }, SPIN_FALLBACK);
  }

  function handleTransitionEnd(event) {
    if (phase !== 'spinning' || event.target !== trackRef.current || event.propertyName !== 'transform') return;
    const selected = db.products.find((product) => product.id === winnerId);
    if (!selected || remainingStock(db, selected) <= 0) { reset(); return; }
    finish(selected.id);
  }

  return <section className="today-experience home-panel" aria-label="Vòng quay hôm nay ăn gì">
    <header className="today-experience-header"><div><span className="today-eyebrow"><Sparkles size={13}/> MỘT VÒNG QUAY · MỘT MÓN NGON</span><h2>Hôm nay <span>ăn gì?</span></h2><p>Chọn khẩu vị, quay một vòng và tìm món ngon tiếp sức.</p></div><Dices className="today-experience-mark" size={60} strokeWidth={1.2} aria-hidden="true"/></header>
    <div className="today-experience-body">
    <div className="client-category-tabs today-category-tabs" role="group" aria-label="Nhóm món gợi ý">{[{ id: 'all', name: 'Tất cả' }, ...db.product_categories].map((item) => <button type="button" key={item.id} disabled={phase === 'spinning'} className={category === item.id ? 'selected' : ''} aria-pressed={category === item.id} onClick={() => onCategoryChange(item.id)}>{item.name}</button>)}</div>
    <div className="today-machine-heading"><span><i/>{phase === 'spinning' ? 'Đang tìm món ngon…' : emptyState ? 'Nhóm món này đã hết hàng' : 'Sẵn sàng khám phá'}</span><span>{available.length} món còn hàng</span></div>
    <div className={`today-wheel ${phase === 'spinning' ? 'spinning' : ''}`} ref={viewportRef} aria-hidden="true">
      <div className="today-wheel-track" ref={trackRef} onTransitionEnd={handleTransitionEnd}>
        {visible.map((product, index) => <div className={`today-wheel-card ${winner && index === (sequence.length === 1 ? 0 : WINNER_INDEX) ? 'is-winner' : ''}`} key={`${product.id}-${index}`}><span className="today-wheel-art"><FoodArt product={product} inline eager/></span><span>{product.name}</span><small>{money(product.current_price)}</small></div>)}
      </div>
      <div className="today-wheel-focus"/>
    </div>
    <div className={`today-outcome ${winner ? 'has-winner' : ''}`} role="status" aria-live="polite">
      {winner ? <><span className="today-outcome-label"><Check size={14}/> MÓN NGON DÀNH CHO BẠN</span><strong>{winner.name}</strong><span>{money(winner.current_price)} · Còn {remainingStock(db, winner)} phần</span></>
        : <><strong>{phase === 'spinning' ? 'Món nào sẽ được chọn đây?' : emptyState ? 'Nhóm món này đã hết hàng' : 'Món ngon tiếp theo của bạn là…'}</strong><span>{phase === 'spinning' ? 'Chờ một chút, vòng quay đang chậm dần.' : emptyState ? 'Hãy chọn nhóm khác để khám phá món còn hàng.' : 'Bấm quay và để NEXORA tạo một bất ngờ nho nhỏ.'}</span></>}
    </div>
    <div className="today-experience-actions"><button className="home-button primary" type="button" disabled={emptyState || phase === 'spinning'} onClick={spin}>{phase === 'done' ? <RotateCw size={18}/> : <Dices size={18}/>} {phase === 'spinning' ? 'Đang quay…' : phase === 'done' ? 'Thử món khác' : 'Quay chọn món ngay'}</button>{winner && <button className="home-button" type="button" onClick={() => setResultOpen(true)}>Xem món & thêm vào giỏ <ArrowUpRight size={17}/></button>}</div>
    <p className="today-stock-note">Món còn nhiều có cơ hội được chọn cao hơn. Bạn luôn có thể quay lại để thử món khác.</p>
    <button type="button" className="home-text-button today-back" onClick={onBack}><ArrowLeft size={14}/> Về thực đơn</button>
    </div>
    {resultOpen && winner && <SuggestionResultDialog db={db} productId={winner.id} cart={cart} onAdd={onAdd} onClose={() => setResultOpen(false)}/>}
  </section>;
}
