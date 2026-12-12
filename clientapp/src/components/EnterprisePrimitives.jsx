import React, { useEffect, useMemo, useRef, useState } from 'react'

export function Icon({ name, size = 16 }) {
  const props = { width: size, height: size, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', strokeWidth: 1.9, strokeLinecap: 'round', strokeLinejoin: 'round' }
  switch (name) {
    case 'dashboard': return <svg {...props}><rect x="3" y="3" width="7" height="9" rx="1.5" /><rect x="14" y="3" width="7" height="5" rx="1.5" /><rect x="14" y="12" width="7" height="9" rx="1.5" /><rect x="3" y="16" width="7" height="5" rx="1.5" /></svg>
    case 'shield':    return <svg {...props}><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" /><path d="m9 12 2 2 4-4" /></svg>
    case 'fileCheck': return <svg {...props}><path d="M14.5 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7.5L14.5 2z" /><polyline points="14 2 14 8 20 8" /><path d="m9 15 2 2 4-4" /></svg>
    case 'printer':   return <svg {...props}><polyline points="6 9 6 2 18 2 18 9" /><path d="M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2" /><rect x="6" y="14" width="12" height="8" /></svg>
    case 'alert':     return <svg {...props}><path d="m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3Z" /><line x1="12" y1="9" x2="12" y2="13" /><line x1="12" y1="17" x2="12.01" y2="17" /></svg>
    case 'users':     return <svg {...props}><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" /><circle cx="9" cy="7" r="4" /><path d="M22 21v-2a4 4 0 0 0-3-3.87" /></svg>
    case 'search':    return <svg {...props}><circle cx="11" cy="11" r="8" /><path d="m21 21-4.3-4.3" /></svg>
    case 'refresh':   return <svg {...props}><polyline points="23 4 23 10 17 10" /><polyline points="1 20 1 14 7 14" /><path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15" /></svg>
    case 'barChart':  return <svg {...props}><line x1="12" y1="20" x2="12" y2="10" /><line x1="18" y1="20" x2="18" y2="4" /><line x1="6" y1="20" x2="6" y2="16" /></svg>
    case 'building':  return <svg {...props}><rect x="4" y="2" width="16" height="20" rx="2" /><line x1="9" y1="6" x2="9" y2="6.01" /><line x1="15" y1="6" x2="15" y2="6.01" /><line x1="9" y1="10" x2="9" y2="10.01" /><line x1="15" y1="10" x2="15" y2="10.01" /><line x1="9" y1="14" x2="9" y2="14.01" /><line x1="15" y1="14" x2="15" y2="14.01" /><path d="M9 22v-4h6v4" /></svg>
    case 'edit':      return <svg {...props}><path d="M11 4H4a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7" /><path d="M18.5 2.5a2.12 2.12 0 0 1 3 3L12 15l-4 1 1-4Z" /></svg>
    case 'trash':     return <svg {...props}><polyline points="3 6 5 6 21 6" /><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6m3 0V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2" /></svg>
    default:          return <svg {...props}><circle cx="12" cy="12" r="9" /><path d="M12 8v4l2.5 2.5" /></svg>
  }
}

export function EnterpriseBarChart({ data = [], height = 200, color = 'var(--brand)', suffix = '', thresholdLine = null }) {
  const max = Math.max(1, thresholdLine || 0, ...data.map(d => Number(d.value) || 0))
  const w = 520, padL = 42, padB = 30, padT = 18, padR = 12
  const cw = w - padL - padR, ch = height - padT - padB
  const step = data.length ? cw / data.length : cw
  const bw = Math.min(44, step * 0.56)
  const thresholdY = thresholdLine != null ? padT + ch * (1 - thresholdLine / max) : null

  return (
    <svg viewBox={`0 0 ${w} ${height}`} style={{ width: '100%', height: 'auto', display: 'block' }}>
      {[0, 0.5, 1].map((t, i) => {
        const y = padT + ch * (1 - t)
        return (
          <g key={i}>
            <line x1={padL} y1={y} x2={w - padR} y2={y} stroke="#e2e8f0" strokeDasharray={t === 0 ? undefined : '3 3'} />
            <text x={padL - 6} y={y + 4} textAnchor="end" fontSize="10" fill="#64748b">{Math.round(max * t)}{suffix}</text>
          </g>
        )
      })}
      {thresholdY != null && (
        <g>
          <line x1={padL} y1={thresholdY} x2={w - padR} y2={thresholdY} stroke="#dc2626" strokeWidth="1.5" strokeDasharray="5 4" />
          <line x1={w - 115} y1={10} x2={w - 95} y2={10} stroke="#dc2626" strokeWidth="1.8" strokeDasharray="4 3" />
          <text x={w - 90} y={13} textAnchor="start" fontSize="9.5" fontWeight="700" fill="#dc2626">Ngưỡng {thresholdLine}{suffix}</text>
        </g>
      )}
      {data.map((d, idx) => {
        const val = Number(d.value) || 0
        const h = Math.max(3, (val / max) * ch)
        const x = padL + idx * step + (step - bw) / 2
        const y = padT + ch - h
        return (
          <g key={idx}>
            <rect x={x} y={y} width={bw} height={h} rx="5" fill={d.color || color} opacity="0.9" />
            <text x={x + bw / 2} y={y - 5} textAnchor="middle" fontSize="10.5" fontWeight="700" fill="#0f172a">{val}{suffix}</text>
            <text x={x + bw / 2} y={height - 10} textAnchor="middle" fontSize="10.5" fill="#64748b">{d.label}</text>
          </g>
        )
      })}
    </svg>
  )
}

export function EnterpriseDonutChart({ slices = [], centerLabel = 'Hợp đồng' }) {
  const totalCount = slices.reduce((a, b) => a + (Number(b.value) || 0), 0)
  const total = totalCount || 1
  const r = 56, c = 2 * Math.PI * r
  let offset = 0
  return (
    <div style={{ display: 'flex', alignItems: 'center', gap: 18, flexWrap: 'wrap' }}>
      <svg width="160" height="160" viewBox="0 0 160 160">
        <circle cx="80" cy="80" r={r} fill="none" stroke="#f1f5f9" strokeWidth="20" />
        {slices.map((s, i) => {
          const val = Number(s.value) || 0
          const frac = val / total
          const el = <circle key={i} cx="80" cy="80" r={r} fill="none" stroke={s.color} strokeWidth="20" strokeDasharray={`${frac * c} ${c}`} strokeDashoffset={-offset} transform="rotate(-90 80 80)" />
          offset += frac * c
          return el
        })}
        <text x="80" y="76" textAnchor="middle" fontSize="22" fontWeight="800" fill="#0f172a">{totalCount}</text>
        <text x="80" y="94" textAnchor="middle" fontSize="10.5" fill="#64748b">{centerLabel}</text>
      </svg>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 6, flex: 1, minWidth: 130 }}>
        {slices.map((s, i) => (
          <div key={i} style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', fontSize: 12.5 }}>
            <span style={{ display: 'inline-flex', alignItems: 'center', gap: 7 }}><span style={{ width: 9, height: 9, borderRadius: 3, background: s.color }} />{s.label}</span>
            <b className="tnum">{s.value}</b>
          </div>
        ))}
      </div>
    </div>
  )
}

export function WorkflowStepper({ steps = [], currentIdx = 0, onSelectStep = null }) {
  return (
    <div className="stepper">
      {steps.map((s, i) => (
        <div
          key={i}
          className={`step-node ${i < currentIdx ? 'done' : i === currentIdx ? 'active' : ''}${onSelectStep ? ' clickable' : ''}`}
          role={onSelectStep ? 'button' : undefined}
          tabIndex={onSelectStep ? 0 : undefined}
          onClick={onSelectStep ? () => onSelectStep(i) : undefined}
          onKeyDown={onSelectStep ? (e) => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onSelectStep(i) } } : undefined}
        >
          <div className="step-dot">{i < currentIdx ? '✓' : i + 1}</div>
          <span className="step-label">{s}</span>
          {i < steps.length - 1 && <div className="step-line" />}
        </div>
      ))}
    </div>
  )
}

export function CommandPalette({ open, onClose, items = [], onNavigate }) {
  const [q, setQ] = useState('')
  const downOnBackdrop = useRef(false)
  useEffect(() => { if (!open) setQ('') }, [open])
  const filtered = useMemo(() => {
    const k = q.trim().toLowerCase()
    return items.filter(it => !k || `${it.label} ${it.group || ''}`.toLowerCase().includes(k))
  }, [items, q])
  if (!open) return null
  return (
    <div
      className="modal-bg top"
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className="modal cmd-modal">
        <div className="modal-head"><h2>Tìm nhanh phân hệ (Ctrl+K)</h2><button type="button" className="btn xs gray" onClick={onClose}>Đóng</button></div>
        <input className="cmd-input" autoFocus placeholder="Gõ tên màn hình..." value={q} onChange={e => setQ(e.target.value)} />
        <div className="cmd-list">
          {filtered.map(it => (
            <button key={it.path} type="button" className="cmd-item" onClick={() => { onNavigate(it.path); onClose() }}>
              <span><b>{it.label}</b></span><span className="muted">{it.group}</span>
            </button>
          ))}
        </div>
      </div>
    </div>
  )
}
