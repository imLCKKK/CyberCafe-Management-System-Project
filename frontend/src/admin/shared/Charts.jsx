import React, { useEffect, useId, useState } from 'react';
import { money } from './adminModel';

export const chartColors = ['#3987ed', '#40b893', '#edb34e', '#9476d9', '#e88188'];
export function TrendChart({ data, series, label = 'Biểu đồ doanh thu', currency = true }) {
  const id = useId();
  const [hidden, setHidden] = useState([]);
  const [focus, setFocus] = useState(null);
  useEffect(() => setFocus(null), [data]);
  const active = series.filter((row) => !hidden.includes(row.key));
  const values = data.flatMap((row) => active.map((entry) => Number(row[entry.key]) || 0));
  const maximum = Math.max(1, ...values), minimum = Math.min(0, ...values);
  const y = (value) => 210 - (value - minimum) / (maximum - minimum) * 170;
  const x = (index) => 48 + index / Math.max(1, data.length - 1) * 630;
  const valueText = (value) => currency ? money(value) : String(value);
  return <div className="admin-chart"><div className="admin-chart-legend">{series.map((entry, index) => <button key={entry.key} aria-pressed={!hidden.includes(entry.key)} onClick={() => setHidden((current) => current.includes(entry.key) ? current.filter((key) => key !== entry.key) : [...current, entry.key])}><i style={{ background: chartColors[index % chartColors.length] }}/>{entry.name}</button>)}</div><div className="admin-chart-scroll"><svg viewBox="0 0 710 250" role="img" aria-labelledby={id}><title id={id}>{label}</title>{[minimum, (maximum + minimum) / 2, maximum].map((value, index) => <g key={index}><line x1="48" x2="678" y1={y(value)} y2={y(value)} stroke="#edf0f4"/><text x="42" y={y(value) + 4} textAnchor="end" fontSize="9" fill="#8a94a3">{currency ? `${Math.round(value / 1000)}k` : Math.round(value)}</text></g>)}{active.map((entry) => { const color = chartColors[series.findIndex((row) => row.key === entry.key) % chartColors.length]; return <g key={entry.key}><polyline points={data.map((row, index) => `${x(index)},${y(Number(row[entry.key]) || 0)}`).join(' ')} fill="none" stroke={color} strokeWidth="2.5" strokeLinejoin="round"/>{data.map((row, index) => <circle key={index} cx={x(index)} cy={y(Number(row[entry.key]) || 0)} r="4" fill={color} stroke="white" strokeWidth="2" tabIndex="0" aria-label={`${row.name}: ${entry.name} ${valueText(row[entry.key])}`} onFocus={() => setFocus({ ...row, key: entry.key, title: entry.name })} onMouseEnter={() => setFocus({ ...row, key: entry.key, title: entry.name })}><title>{`${row.name}: ${entry.name} ${valueText(row[entry.key])}`}</title></circle>)}</g>; })}{data.map((row, index) => (data.length <= 10 || index % Math.ceil(data.length / 8) === 0 || index === data.length - 1) && <text key={index} x={x(index)} y="239" textAnchor="middle" fontSize="9" fill="#8a94a3">{row.name}</text>)}</svg></div><div className="admin-chart-readout" aria-live="polite">{focus ? `${focus.name} · ${focus.title}: ${valueText(focus[focus.key])}` : 'Di chuột hoặc chọn một điểm để xem số liệu. Nhấn chú giải để ẩn/hiện chuỗi.'}</div><details className="admin-chart-data"><summary>Xem dữ liệu biểu đồ</summary><div className="cafe-table-wrap"><table className="cafe-table"><thead><tr><th>Ngày</th>{series.map((entry) => <th key={entry.key}>{entry.name}</th>)}</tr></thead><tbody>{data.map((row) => <tr key={row.day || row.name}><td>{row.day || row.name}</td>{series.map((entry) => <td key={entry.key}>{valueText(row[entry.key])}</td>)}</tr>)}</tbody></table></div></details></div>;
}
export function DonutChart({ data, label = 'Phân bổ', currency = false }) {
  const total = data.reduce((sum, row) => sum + Math.max(0, row.value), 0);
  let offset = 0;
  return <div className="admin-donut"><svg viewBox="0 0 180 180" role="img" aria-label={`${label}: ${total}`}><circle cx="90" cy="90" r="64" fill="none" stroke="var(--line, #eff2f6)" strokeWidth="19"/>{data.map((row, index) => { const length = total ? Math.max(0, row.value) / total * 402.124 : 0; const before = offset; offset += length; return <circle key={row.name} cx="90" cy="90" r="64" fill="none" stroke={chartColors[index % chartColors.length]} strokeWidth="19" strokeDasharray={`${length} ${402.124 - length}`} strokeDashoffset={-before} transform="rotate(-90 90 90)"><title>{`${row.name}: ${currency ? money(row.value) : row.value}`}</title></circle>; })}<text x="90" y="86" textAnchor="middle" fill="var(--text, #283447)" fontSize="23" fontWeight="600">{currency ? `${Math.round(total / 1000)}k` : total}</text><text x="90" y="107" textAnchor="middle" fill="var(--muted, #8a94a3)" fontSize="10">{label}</text></svg><ul>{data.map((row, index) => <li key={row.name}><i style={{ background: chartColors[index % chartColors.length] }}/><span>{row.name}</span><strong>{currency ? money(row.value) : row.value}</strong></li>)}</ul>{!total && <p className="admin-form-note">Chưa có dữ liệu trong phạm vi đã chọn.</p>}</div>;
}
export function SignedBarChart({ data, label = 'Biểu đồ giá trị có dấu', currency = true, formatValue }) {
  const id = useId();
  const total = data.reduce((sum, row) => sum + (Number(row.value) || 0), 0);
  const maxAbs = Math.max(1, ...data.map((row) => Math.abs(Number(row.value) || 0)));
  const fmt = (value) => (formatValue ? formatValue(value) : currency ? money(value) : String(value));
  const zeroX = 210;
  const halfWidth = 115;
  const rowHeight = 46;
  const height = Math.max(108, data.length * rowHeight + 36);
  return (
    <div className="admin-signed-bars">
      <svg viewBox={`0 0 430 ${height}`} role="img" aria-labelledby={id}>
        <title id={id}>{`${label}: ${fmt(total)}`}</title>
        <line x1={zeroX} x2={zeroX} y1="14" y2={height - 20} stroke="var(--line, #475569)" strokeWidth="1.5" strokeDasharray="3 3" />
        <text x={zeroX} y={height - 6} textAnchor="middle" fontSize="10" fill="var(--muted, #8a94a3)">0</text>
        <text x={zeroX - halfWidth} y={height - 6} textAnchor="start" fontSize="10" fill="var(--muted, #8a94a3)">{currency ? `-${Math.round(maxAbs / 1000)}k` : `-${maxAbs}`}</text>
        <text x={zeroX + halfWidth} y={height - 6} textAnchor="end" fontSize="10" fill="var(--muted, #8a94a3)">{currency ? `+${Math.round(maxAbs / 1000)}k` : `+${maxAbs}`}</text>
        {data.map((row, index) => {
          const val = Number(row.value) || 0;
          const barWidth = val === 0 ? 0 : Math.max(4, Math.abs(val) / maxAbs * halfWidth);
          const barX = val < 0 ? zeroX - barWidth : zeroX;
          const y = 20 + index * rowHeight;
          const color = val < 0 ? 'var(--danger, #e88188)' : chartColors[index % chartColors.length];
          return (
            <g key={row.name}>
              <text x="6" y={y + 16} fontSize="12" fill="var(--text, #e5f0ff)" fontWeight="500">{row.name}</text>
              <rect x={zeroX - halfWidth} y={y + 4} width={halfWidth * 2} height="16" rx="4" fill="var(--panel2, rgba(255,255,255,0.04))" />
              {barWidth > 0
                ? <rect x={barX} y={y + 4} width={barWidth} height="16" rx="4" fill={color}><title>{`${row.name}: ${fmt(val)}`}</title></rect>
                : <circle cx={zeroX} cy={y + 12} r="3.5" fill="var(--muted, #8a94a3)"><title>{`${row.name}: ${fmt(val)}`}</title></circle>}
              <text x="424" y={y + 16} textAnchor="end" fontSize="12" fontWeight="600" fill={val < 0 ? 'var(--danger, #e88188)' : 'var(--text, #e5f0ff)'}>{fmt(val)}</text>
            </g>
          );
        })}
      </svg>
      <div className="admin-signed-bars-summary">
        <span>Tổng {label.toLowerCase()}</span>
        <strong className={total < 0 ? 'negative' : ''}>{fmt(total)}</strong>
      </div>
    </div>
  );
}
