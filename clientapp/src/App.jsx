import React, { useEffect, useMemo, useState } from 'react'
import { NavLink, Outlet, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { api, fmtMoney, fmtDate, TYPES, STATUS, CLAIMS } from './api'
import { CommandPalette, EnterpriseBarChart, EnterpriseDonutChart, Icon, WorkflowStepper } from './components/EnterprisePrimitives'

function Badge({ text, css }) { return <span className={`badge ${css || 'secondary'}`}>{text}</span> }
function Flash({ msg, onClose }) {
  if (!msg) return null
  return <div className={`flash ${msg.ok ? 'ok' : 'err'}`}><span>{msg.text}</span>{onClose && <button className="btn xs gray" onClick={onClose}>Đóng</button>}</div>
}
function Drawer({ title, onClose, foot, children }) {
  return (
    <div className="drawer-bg" onClick={onClose}>
      <aside className="drawer" role="dialog" onClick={e => e.stopPropagation()}>
        <div className="drawer-head"><h2>{title}</h2><button className="btn xs gray" onClick={onClose}>Đóng</button></div>
        <div className="drawer-body">{children}</div>
        <div className="drawer-foot">{foot || <button className="btn gray sm" onClick={onClose}>Đóng</button>}</div>
      </aside>
    </div>
  )
}
function Modal({ title, onClose, foot, children }) {
  return (
    <div className="modal-bg" onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="modal-head"><h2>{title}</h2><button className="btn xs gray" onClick={onClose}>Đóng</button></div>
        <div className="modal-body">{children}</div>
        {foot && <div className="modal-foot">{foot}</div>}
      </div>
    </div>
  )
}

const MODULES = [
  { key: 'overview', label: 'Tổng quan', icon: 'dashboard', defaultTo: '/', items: [
    { to: '/', label: 'Bảng điều hành Bảo hiểm', icon: 'dashboard', end: true }
  ]},
  { key: 'policies', label: 'Hợp đồng BH', icon: 'shield', defaultTo: '/policies', items: [
    { to: '/policies', label: 'Danh sách Hợp đồng & Thu phí', icon: 'shield', end: true }
  ]},
  { key: 'claims', label: 'Bồi thường', icon: 'alert', defaultTo: '/claims', items: [
    { to: '/claims', label: 'Giám định & Chi trả Bồi thường', icon: 'alert', end: true }
  ]},
  { key: 'insurers', label: 'Đối tác BH', icon: 'users', defaultTo: '/insurers', items: [
    { to: '/insurers', label: 'Công ty Bảo hiểm liên kết', icon: 'users', end: true }
  ]}
]

function Layout() {
  const loc = useLocation()
  const nav = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [navQ, setNavQ] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [exporting, setExporting] = useState(false)
  const [exportingPdf, setExportingPdf] = useState(false)
  const [topErr, setTopErr] = useState('')

  const handleExportWorkbook = async () => {
    setExporting(true)
    setTopErr('')
    try {
      await api.exportWorkbook()
    } catch (e) {
      setTopErr(e.message || 'Không thể xuất Excel.')
    } finally {
      setExporting(false)
    }
  }

  const handleExportPdf = async () => {
    setExportingPdf(true)
    setTopErr('')
    try {
      await api.exportSummaryPdf()
    } catch (e) {
      setTopErr(e.message || 'Không thể xuất PDF.')
    } finally {
      setExportingPdf(false)
    }
  }

  const activeMod = useMemo(() => {
    for (const m of MODULES) {
      if (m.items.some(it => it.to === loc.pathname)) return m
    }
    return MODULES[0]
  }, [loc.pathname])

  useEffect(() => {
    const onKey = (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); setCmdOpen(v => !v) }
      else if (e.key === 'Escape') setCmdOpen(false)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const commandItems = useMemo(() => MODULES.flatMap(m => m.items.map(it => ({ label: it.label, group: m.label, path: it.to }))), [])
  const activeItem = activeMod.items.find(it => it.to === loc.pathname) || activeMod.items[0]
  const filteredItems = activeMod.items.filter(it => !navQ.trim() || it.label.toLowerCase().includes(navQ.trim().toLowerCase()))

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <NavLink to="/" className="vc-brand">
          <div className="vc-brand-mark">MI</div>
          <div>
            <div className="vc-brand-name">MiniInsurance</div>
            <div className="vc-brand-sub">Bảo hiểm Xe &amp; Bồi thường</div>
          </div>
        </NavLink>
        <nav className="vc-top-tabs">
          {MODULES.map(m => (
            <button key={m.key} type="button" className={`vc-top-tab ${activeMod.key === m.key ? 'active' : ''}`} onClick={() => { setNavQ(''); nav(m.defaultTo) }}>
              <Icon name={m.icon} size={15} /><span>{m.label}</span>
            </button>
          ))}
        </nav>
        <div className="vc-top-right">
          <button type="button" className="vc-top-btn" disabled={exporting} onClick={handleExportWorkbook}>
            <Icon name="fileCheck" size={14} /><span>{exporting ? 'Đang xuất Excel...' : 'Xuất Excel Bảo hiểm (.xlsx)'}</span>
          </button>
          <button type="button" className="vc-top-btn" disabled={exportingPdf} onClick={handleExportPdf}>
            <Icon name="printer" size={14} /><span>{exportingPdf ? 'Đang tạo PDF...' : 'In / Tải PDF'}</span>
          </button>
          <button type="button" className="vc-top-btn" onClick={() => setCmdOpen(true)}>
            <Icon name="search" size={14} /><span>Tìm nhanh</span><span className="vc-kbd">Ctrl+K</span>
          </button>
          <a className="vc-top-btn" href="https://minisso.onrender.com/portal" target="_blank" rel="noreferrer">Portal ↗</a>
        </div>
      </header>

      <div className="vc-body">
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">{activeMod.label}</span>
            <button type="button" className="vc-collapse-btn" onClick={() => setCollapsed(v => !v)}>⇄</button>
          </div>
          <div className="vc-sidebar-search"><input placeholder="Lọc chức năng..." value={navQ} onChange={e => setNavQ(e.target.value)} /></div>
          <div className="vc-subnav">
            {filteredItems.map(it => (
              <NavLink key={it.to} to={it.to} end={it.end} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                <Icon name={it.icon} size={15} /><span>{it.label}</span>
              </NavLink>
            ))}
          </div>
          <div className="vc-sidebar-foot">
            <span>Bảo hiểm Ô tô</span>
            <a href="/Policy" style={{ color: 'var(--brand)', fontWeight: 600, textDecoration: 'none' }}>Bản in MVC</a>
          </div>
        </aside>

        <main className="vc-main">
          <div className="vc-subbar">
            <div className="breadcrumb"><span>{activeMod.label}</span><span>/</span><strong>{activeItem.label}</strong></div>
            <div className="row" id="subbar-slot" />
          </div>
          <div className="content-body">
            {topErr && <Flash msg={{ ok: false, text: topErr }} onClose={() => setTopErr('')} />}
            <Outlet />
          </div>
        </main>
      </div>
      <CommandPalette open={cmdOpen} onClose={() => setCmdOpen(false)} items={commandItems} onNavigate={(p) => nav(p)} />
    </div>
  )
}

function Dashboard() {
  const nav = useNavigate()
  const [d, setD] = useState(null)
  const [policies, setPolicies] = useState([])
  const [openId, setOpenId] = useState(null)

  const load = () => {
    api.dashboard().then(r => setD(r.data))
    api.policies().then(r => setPolicies(r.data))
  }
  useEffect(() => { load() }, [])
  if (!d) return <div className="card"><span className="muted">Đang tải dữ liệu...</span></div>

  const byStatus = [
    { label: 'Chờ đóng phí', value: policies.filter(p => p.status === 0).length, color: '#d97706' },
    { label: 'Đang hiệu lực', value: policies.filter(p => p.status === 1).length, color: '#059669' },
    { label: 'Hết hạn', value: policies.filter(p => p.status === 2).length, color: '#0284c7' },
    { label: 'Đã hủy', value: policies.filter(p => p.status === 3).length, color: '#64748b' }
  ]

  return (
    <>
      <div className="kpi-grid">
        <div className="kpi" onClick={() => nav('/policies')}>
          <div className="kpi-top"><span className="kpi-label">Tổng Hợp đồng BH</span><div className="kpi-icon"><Icon name="shield" /></div></div>
          <div className="kpi-val">{d.policies}</div>
          <div className="kpi-sub">Đang hiệu lực: {d.active}</div>
        </div>
        <div className="kpi" onClick={() => nav('/policies')}>
          <div className="kpi-top"><span className="kpi-label">Sắp hết hạn (30 ngày)</span><div className="kpi-icon"><Icon name="alert" /></div></div>
          <div className="kpi-val" style={{ color: 'var(--warn)' }}>{d.expiringSoon}</div>
          <div className="kpi-sub">Cần liên hệ tái tục</div>
        </div>
        <div className="kpi" onClick={() => nav('/claims')}>
          <div className="kpi-top"><span className="kpi-label">Hồ sơ bồi thường mở</span><div className="kpi-icon"><Icon name="fileCheck" /></div></div>
          <div className="kpi-val">{d.openClaims}</div>
          <div className="kpi-sub">Chờ giám định / chi trả</div>
        </div>
        <div className="kpi" onClick={() => nav('/policies')}>
          <div className="kpi-top"><span className="kpi-label">Phí bảo hiểm thu tháng</span><div className="kpi-icon"><Icon name="dashboard" /></div></div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(d.premiumMonth)}</div>
          <div className="kpi-sub">Doanh thu thực thu</div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h3 className="card-title">Số lượng hợp đồng theo Loại hình BH</h3><span className="muted">Phân bổ sản phẩm</span></div>
          <EnterpriseBarChart data={d.byType.map(t => ({ label: t.type, value: t.count }))} />
        </div>
        <div className="card">
          <div className="card-header"><h3 className="card-title">Trạng thái Hợp đồng BH</h3><span className="muted">Tổng quan danh mục</span></div>
          <EnterpriseDonutChart slices={byStatus} centerLabel="Hợp đồng" />
        </div>
      </div>

      <div className="card" style={{ padding: 0 }}>
        <div className="card-header" style={{ padding: '16px 20px', marginBottom: 0 }}>
          <h3 className="card-title">Hợp đồng bảo hiểm gần đây</h3>
          <button className="btn ghost sm" onClick={() => nav('/policies')}>Xem tất cả →</button>
        </div>
        <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
          <table>
            <thead><tr><th>Số HĐ</th><th>Khách hàng</th><th>Biển số / Xe</th><th>Loại BH</th><th>Thẩm định</th><th className="right">Phí BH</th><th>Trạng thái</th></tr></thead>
            <tbody>
              {policies.slice(0, 6).map(p => (
                <tr key={p.id} className="clickable" onClick={() => setOpenId(p.id)}>
                  <td className="mono"><b>{p.code}</b></td>
                  <td><b>{p.customerName}</b></td>
                  <td><span className="mono">{p.vehiclePlate}</span> · {p.vehicleModel || '—'}</td>
                  <td>{p.type}</td>
                  <td><span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span></td>
                  <td className="right tnum"><b>{fmtMoney(p.premium)}</b></td>
                  <td><Badge text={p.statusText} css={p.statusCss} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
      {openId && <PolicyDrawer id={openId} onClose={() => setOpenId(null)} onChanged={load} />}
    </>
  )
}

function Policies() {
  const [rows, setRows] = useState([])
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
  const [openId, setOpenId] = useState(null)
  const [creating, setCreating] = useState(false)
  const [msg, setMsg] = useState(null)

  const load = () => api.policies(status === '' ? null : Number(status), q).then(r => setRows(r.data))
  useEffect(() => { load() }, [status])

  const printCert = async (e, p) => {
    e.stopPropagation()
    try { await api.exportPolicyCertificate(p.id, p.code) }
    catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="filter-bar">
        <div className="f-item"><label>Tìm số HĐ / Khách hàng / Biển số</label><input placeholder="VD: 30A-123.45, Nguyễn Văn An..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load()} /></div>
        <div className="f-item" style={{ maxWidth: 180 }}><label>Trạng thái</label><select value={status} onChange={e => setStatus(e.target.value)}><option value="">Tất cả</option>{STATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}</select></div>
        <button className="btn ghost sm" onClick={load}>Tìm kiếm</button>
        <button className="btn sm" onClick={() => setCreating(true)}>+ Cấp Hợp đồng BH</button>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Số HĐ</th><th>Khách hàng</th><th>Biển số / Xe</th><th>Công ty BH</th><th>Loại BH</th><th>Thẩm định</th><th className="right">Phí BH</th><th>Hết hạn</th><th>Trạng thái</th><th>In ấn</th></tr></thead>
            <tbody>
              {rows.map(p => (
                <tr key={p.id} className="clickable" onClick={() => setOpenId(p.id)}>
                  <td className="mono"><b>{p.code}</b></td>
                  <td><b>{p.customerName}</b></td>
                  <td><span className="mono">{p.vehiclePlate}</span><div className="muted">{p.vehicleModel || '—'} ({p.vehicleYear})</div></td>
                  <td>{p.insurer}</td>
                  <td>{p.type}</td>
                  <td><span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span></td>
                  <td className="right tnum"><b>{fmtMoney(p.premium)}</b><div className="muted">Đã thu: {fmtMoney(p.paid)}</div></td>
                  <td>{fmtDate(p.endDate)}{p.expiringSoon && <span className="badge warning" style={{ marginLeft: 4 }}>{p.daysToExpiry}N</span>}</td>
                  <td><Badge text={p.statusText} css={p.statusCss} /></td>
                  <td onClick={e => e.stopPropagation()}><button type="button" className="btn ghost xs" onClick={e => printCert(e, p)}>In Giấy chứng nhận (.pdf)</button></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={10} className="muted">Không có hợp đồng phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {openId && <PolicyDrawer id={openId} onClose={() => setOpenId(null)} onChanged={load} />}
      {creating && <PolicyForm onClose={() => setCreating(false)} onSaved={() => { setCreating(false); load() }} />}
    </>
  )
}

function PolicyDrawer({ id, onClose, onChanged }) {
  const [p, setP] = useState(null)
  const [msg, setMsg] = useState(null)
  const [pay, setPay] = useState('')
  const [uwNote, setUwNote] = useState('')
  const [claim, setClaim] = useState({ description: '', claimAmount: '' })

  const load = () => api.policy(id).then(r => setP(r.data))
  useEffect(() => { load() }, [id])

  const flash = (ok, text) => { setMsg({ ok, text }); setTimeout(() => setMsg(null), 4000) }
  const act = async (fn, okMsg) => {
    try { const r = await fn(); flash(true, okMsg || r.data?.msg || 'Thao tác thành công.'); load(); onChanged() }
    catch (e) { flash(false, e.message) }
  }

  if (!p) return <Drawer title="Đang tải hợp đồng..." onClose={onClose}><span className="muted">Đang tải...</span></Drawer>

  const stepIdx = p.status === 1 ? (p.claims.length > 0 ? 3 : 2) : (p.underwritingStatus === 1 ? 1 : 0)

  return (
    <Drawer title={`${p.code} — ${p.customerName}`} onClose={onClose}
      foot={<>
        <button className="btn ghost sm" onClick={() => api.exportPolicyCertificate(id, p.code).catch(e => flash(false, e.message))}>In Giấy chứng nhận (.pdf)</button>
        <button className="btn gray sm" onClick={onClose}>Đóng</button>
        {p.status !== 3 && <button className="btn danger sm" onClick={() => act(() => api.cancel(id), 'Đã hủy hợp đồng.')}>Hủy hợp đồng</button>}
      </>}>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="row" style={{ marginBottom: 10 }}>
        <Badge text={p.statusText} css={p.statusCss} />
        <span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span>
        <span className="badge primary">{p.typeText}</span>
      </div>

      <WorkflowStepper steps={['Tạo HĐ & Tính phí', 'Thẩm định (Underwriting)', 'Thu phí & Kích hoạt', 'Bồi thường']} currentIdx={stepIdx} />

      <div className="dl">
        <div className="dl-item"><span className="k">Xe / Biển số</span><span className="v"><span className="mono">{p.vehiclePlate}</span> · {p.vehicleModel || '—'} ({p.vehicleYear})</span></div>
        <div className="dl-item"><span className="k">Công ty BH</span><span className="v">{p.insurer}</span></div>
        <div className="dl-item"><span className="k">Số tiền bảo hiểm</span><span className="v tnum">{fmtMoney(p.sumInsured)}</span></div>
        <div className="dl-item"><span className="k">Phí BH / Đã thu</span><span className="v tnum"><b>{fmtMoney(p.premium)}</b> ({fmtMoney(p.paid)})</span></div>
        <div className="dl-item"><span className="k">Thời hạn hiệu lực</span><span className="v">{fmtDate(p.startDate)} → {fmtDate(p.endDate)}</span></div>
        <div className="dl-item"><span className="k">SĐT khách hàng</span><span className="v">{p.customerPhone || '—'}</span></div>
      </div>

      {p.underwritingStatus === 0 && p.status !== 3 && (
        <>
          <div className="section-h">Thẩm định Hợp đồng (Underwriting)</div>
          <div className="row">
            <input placeholder="Ghi chú thẩm định (tình trạng xe, hồ sơ...)" value={uwNote} onChange={e => setUwNote(e.target.value)} style={{ flex: 1 }} />
            <button className="btn success sm" onClick={() => act(() => api.underwrite(id, { approve: true, by: 'Giám định viên', note: uwNote || 'Đủ điều kiện cấp đơn' }))}>Duyệt thẩm định</button>
            <button className="btn danger sm" onClick={() => act(() => api.underwrite(id, { approve: false, by: 'Giám định viên', note: uwNote || 'Không đạt thẩm định' }))}>Từ chối</button>
          </div>
        </>
      )}

      {p.status === 0 && p.underwritingStatus !== 2 && (
        <>
          <div className="section-h">Ghi nhận Thu phí &amp; Kích hoạt</div>
          <div className="row">
            <input type="number" style={{ maxWidth: 200 }} value={pay} onChange={e => setPay(e.target.value)} placeholder={String(p.premium - p.paid)} />
            <button className="btn sm" onClick={() => act(() => api.receipt(id, { amount: Number(pay || (p.premium - p.paid)), method: 'Chuyển khoản' }))}>Ghi thu phí</button>
          </div>
        </>
      )}

      {p.receipts.length > 0 && (
        <>
          <div className="section-h">Biên nhận thu phí ({p.receipts.length})</div>
          <div className="table-wrap"><table><thead><tr><th>Ngày thu</th><th>Hình thức</th><th className="right">Số tiền</th></tr></thead><tbody>
            {p.receipts.map((r, i) => <tr key={i}><td>{fmtDate(r.paidAt)}</td><td>{r.method}</td><td className="right tnum">{fmtMoney(r.amount)}</td></tr>)}
          </tbody></table></div>
        </>
      )}

      <div className="section-h">Yêu cầu bồi thường ({p.claims.length})</div>
      {p.claims.length > 0 && (
        <div className="table-wrap" style={{ marginBottom: 10 }}><table><thead><tr><th>Mã</th><th>Sự cố</th><th className="right">Yêu cầu</th><th className="right">Duyệt</th><th>Trạng thái</th></tr></thead><tbody>
          {p.claims.map(c => (
            <tr key={c.id}><td className="mono"><b>{c.code}</b></td><td>{c.description}</td><td className="right tnum">{fmtMoney(c.claimAmount)}</td><td className="right tnum">{c.assessedAmount ? fmtMoney(c.assessedAmount) : '—'}</td><td><Badge text={c.statusText} css={c.statusCss} /></td></tr>
          ))}
        </tbody></table></div>
      )}

      {p.status === 1 && (
        <div className="row">
          <input placeholder="Mô tả sự cố va chạm..." value={claim.description} onChange={e => setClaim({ ...claim, description: e.target.value })} style={{ flex: 2 }} />
          <input type="number" placeholder="Số tiền YC (đ)" value={claim.claimAmount} onChange={e => setClaim({ ...claim, claimAmount: e.target.value })} style={{ maxWidth: 160 }} />
          <button className="btn warning sm" onClick={() => act(async () => { const r = await api.fileClaim(id, { description: claim.description, claimAmount: Number(claim.claimAmount || 0) }); setClaim({ description: '', claimAmount: '' }); return r }, 'Đã khai báo yêu cầu bồi thường.')}>+ Khai báo BT</button>
        </div>
      )}
    </Drawer>
  )
}

function PolicyForm({ onClose, onSaved }) {
  const [insurers, setInsurers] = useState([])
  const [f, setF] = useState({ customerName: '', customerPhone: '', vehiclePlate: '', vehicleModel: 'Hyundai Accent', vehicleYear: 2026, insurerId: '', type: 1, sumInsured: 560000000, premium: 7560000 })
  const [calcNote, setCalcNote] = useState('')
  const [err, setErr] = useState('')

  useEffect(() => {
    api.insurers().then(r => { setInsurers(r.data); if (r.data[0]) setF(s => ({ ...s, insurerId: r.data[0].id })) })
  }, [])

  const calc = (type, sum, yr) => {
    api.calcPremium(Number(type), Number(sum || 0), Number(yr || 2026)).then(r => {
      setF(s => ({ ...s, premium: r.data.premium }))
      setCalcNote(r.data.formulaNote)
    }).catch(() => {})
  }

  const up = (k, v) => {
    const next = { ...f, [k]: v }
    setF(next)
    if (k === 'type' || k === 'sumInsured' || k === 'vehicleYear') {
      calc(next.type, next.sumInsured, next.vehicleYear)
    }
  }

  const save = async () => {
    try {
      await api.createPolicy({ ...f, insurerId: Number(f.insurerId), type: Number(f.type), vehicleYear: Number(f.vehicleYear), sumInsured: Number(f.sumInsured), premium: Number(f.premium) })
      onSaved()
    } catch (e) { setErr(e.message) }
  }

  return (
    <Modal title="Cấp Hợp đồng Bảo hiểm Xe (Tính phí tự động)" onClose={onClose}
      foot={<><button className="btn gray sm" onClick={onClose}>Hủy</button><button className="btn sm" onClick={save}>Tạo Hợp đồng</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <div><label>Khách hàng *</label><input value={f.customerName} onChange={e => up('customerName', e.target.value)} /></div>
        <div><label>Số điện thoại</label><input value={f.customerPhone} onChange={e => up('customerPhone', e.target.value)} /></div>
        <div><label>Biển số xe *</label><input value={f.vehiclePlate} onChange={e => up('vehiclePlate', e.target.value)} placeholder="30K-..." /></div>
        <div><label>Dòng xe / Năm SX</label><div className="row"><input value={f.vehicleModel} onChange={e => up('vehicleModel', e.target.value)} style={{ flex: 2 }} /><input type="number" value={f.vehicleYear} onChange={e => up('vehicleYear', e.target.value)} style={{ maxWidth: 90 }} /></div></div>
        <div><label>Công ty BH</label><select value={f.insurerId} onChange={e => up('insurerId', e.target.value)}>{insurers.map(i => <option key={i.id} value={i.id}>{i.name}</option>)}</select></div>
        <div><label>Loại hình BH</label><select value={f.type} onChange={e => up('type', e.target.value)}>{TYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></div>
        <div><label>Số tiền bảo hiểm (Giá trị xe)</label><input type="number" value={f.sumInsured} onChange={e => up('sumInsured', e.target.value)} /></div>
        <div><label>Phí bảo hiểm tính được (₫)</label><input type="number" value={f.premium} onChange={e => up('premium', e.target.value)} /></div>
      </div>
      {calcNote && <p className="muted" style={{ marginTop: 10 }}>Công thức áp dụng: <b>{calcNote}</b></p>}
    </Modal>
  )
}

function ClaimsPage() {
  const [rows, setRows] = useState([])
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
  const [selected, setSelected] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => api.claims(status === '' ? null : Number(status), q).then(r => setRows(r.data))
  useEffect(() => { load() }, [status])

  const printAssessment = async (e, c) => {
    e.stopPropagation()
    try { await api.exportClaimAssessment(c.id, c.code) }
    catch (err) { setMsg({ ok: false, text: err.message }) }
  }

  return (
    <>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="filter-bar">
        <div className="f-item"><label>Tìm mã BT / Hợp đồng / Biển số</label><input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load()} placeholder="VD: BT26..., 30A..." /></div>
        <div className="f-item" style={{ maxWidth: 180 }}><label>Trạng thái</label><select value={status} onChange={e => setStatus(e.target.value)}><option value="">Tất cả</option>{CLAIMS.map((s, i) => <option key={i} value={i}>{s}</option>)}</select></div>
        <button className="btn ghost sm" onClick={load}>Lọc hồ sơ</button>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã BT</th><th>Số HĐ / Khách</th><th>Biển số</th><th>Sự cố tổn thất</th><th className="right">YC bồi thường</th><th className="right">Mức duyệt</th><th>Trạng thái</th><th>In ấn</th></tr></thead>
            <tbody>
              {rows.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setSelected(c)}>
                  <td className="mono"><b>{c.code}</b></td>
                  <td><span className="mono">{c.policyCode}</span><div className="muted">{c.customerName}</div></td>
                  <td className="mono">{c.vehiclePlate}</td>
                  <td>{c.description}</td>
                  <td className="right tnum">{fmtMoney(c.claimAmount)}</td>
                  <td className="right tnum"><b>{c.assessedAmount ? fmtMoney(c.assessedAmount) : '—'}</b></td>
                  <td><Badge text={c.statusText} css={c.statusCss} /></td>
                  <td onClick={e => e.stopPropagation()}><button type="button" className="btn ghost xs" onClick={e => printAssessment(e, c)}>In Biên bản giám định (.pdf)</button></td>
                </tr>
              ))}
              {rows.length === 0 && <tr><td colSpan={8} className="muted">Chưa có hồ sơ bồi thường nào.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {selected && <ClaimDrawer claim={selected} onClose={() => setSelected(null)} onChanged={() => { setSelected(null); load() }} />}
    </>
  )
}

function ClaimDrawer({ claim, onClose, onChanged }) {
  const [amt, setAmt] = useState(String(claim.assessedAmount || claim.claimAmount))
  const [note, setNote] = useState(claim.assessmentNote || '')
  const [refNo, setRefNo] = useState(claim.payoutRefNo || '')
  const [msg, setMsg] = useState(null)

  const run = async (fn) => {
    try { const r = await fn(); setMsg({ ok: true, text: r.data?.msg || 'Thành công' }); setTimeout(onChanged, 450) }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <Drawer title={`Hồ sơ bồi thường ${claim.code}`} onClose={onClose}
      foot={<>
        <button className="btn ghost sm" onClick={() => api.exportClaimAssessment(claim.id, claim.code).catch(e => setMsg({ ok: false, text: e.message }))}>In Biên bản giám định (.pdf)</button>
        <button className="btn gray sm" onClick={onClose}>Đóng</button>
        {claim.status === 0 && <>
          <button className="btn danger sm" onClick={() => run(() => api.assessClaim(claim.id, { approve: false, assessedAmount: 0, note: note || 'Không thuộc phạm vi BH', by: 'Giám định viên' }))}>Từ chối</button>
          <button className="btn sm" onClick={() => run(() => api.assessClaim(claim.id, { approve: true, assessedAmount: Number(amt || claim.claimAmount), note: note || 'Đủ hồ sơ giám định', by: 'Giám định viên' }))}>Duyệt giám định</button>
        </>}
        {claim.status === 1 && <button className="btn success sm" onClick={() => run(() => api.payoutClaim(claim.id, { refNo }))}>Chi trả bồi thường</button>}
      </>}>
      <Flash msg={msg} />
      <div className="row" style={{ marginBottom: 12 }}><Badge text={claim.statusText} css={claim.statusCss} /> <span className="mono muted">HĐ: {claim.policyCode} · {claim.vehiclePlate}</span></div>
      <div className="dl">
        <div className="dl-item"><span className="k">Khách hàng</span><span className="v">{claim.customerName}</span></div>
        <div className="dl-item"><span className="k">Công ty BH</span><span className="v">{claim.insurer}</span></div>
        <div className="dl-item"><span className="k">Số tiền yêu cầu</span><span className="v tnum">{fmtMoney(claim.claimAmount)}</span></div>
        <div className="dl-item"><span className="k">Mức giám định duyệt</span><span className="v tnum"><b>{claim.assessedAmount ? fmtMoney(claim.assessedAmount) : 'Chưa giám định'}</b></span></div>
        <div className="dl-item"><span className="k">Ngày xảy ra sự cố</span><span className="v">{fmtDate(claim.incidentDate)}</span></div>
        <div className="dl-item"><span className="k">Chứng từ chi trả</span><span className="v mono">{claim.payoutRefNo || '—'}</span></div>
      </div>
      <div className="section-h">Nội dung tổn thất</div>
      <p>{claim.description}</p>

      {claim.status === 0 && (
        <>
          <div className="section-h">Giám định tổn thất (Claim Assessment)</div>
          <div className="form-grid">
            <div><label>Số tiền duyệt chi (₫)</label><input type="number" value={amt} onChange={e => setAmt(e.target.value)} /></div>
            <div><label>Kết luận giám định</label><input value={note} onChange={e => setNote(e.target.value)} placeholder="VD: Duyệt thay thế phụ tùng chính hãng" /></div>
          </div>
        </>
      )}
      {claim.status === 1 && (
        <>
          <div className="section-h">Ủy nhiệm chi &amp; Chi trả (Payout)</div>
          <label>Số chứng từ chuyển khoản (UNC)</label>
          <input value={refNo} onChange={e => setRefNo(e.target.value)} placeholder="VD: UNC-PVI-2603..." />
        </>
      )}
    </Drawer>
  )
}

function Insurers() {
  const [rows, setRows] = useState([])
  const [f, setF] = useState({ name: '', code: '', hotline: '' })
  const [err, setErr] = useState('')
  const [selected, setSelected] = useState(null)

  const load = () => api.insurers().then(r => setRows(r.data))
  useEffect(() => { load() }, [])

  const add = async () => {
    try { if (!f.name) return; await api.createInsurer(f); setF({ name: '', code: '', hotline: '' }); load() }
    catch (e) { setErr(e.message) }
  }

  return (
    <>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="card">
        <div className="card-header"><h3 className="card-title">Thêm đối tác Công ty Bảo hiểm</h3></div>
        <div className="row">
          <div style={{ maxWidth: 140 }}><label>Mã viết tắt</label><input value={f.code} onChange={e => setF({ ...f, code: e.target.value })} placeholder="PVI, MIC..." /></div>
          <div style={{ flex: 2 }}><label>Tên công ty *</label><input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></div>
          <div style={{ flex: 1 }}><label>Hotline cứu hộ</label><input value={f.hotline} onChange={e => setF({ ...f, hotline: e.target.value })} /></div>
          <div style={{ alignSelf: 'flex-end' }}><button className="btn" onClick={add}>+ Thêm đối tác</button></div>
        </div>
      </div>
      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Mã</th><th>Tên Công ty Bảo hiểm</th><th>Hotline</th></tr></thead>
            <tbody>{rows.map(i => <tr key={i.id} className="clickable" onClick={() => setSelected(i)}><td className="mono"><b>{i.code}</b></td><td><b>{i.name}</b></td><td className="mono">{i.hotline || '—'}</td></tr>)}</tbody>
          </table>
        </div>
      </div>
      {selected && (
        <Drawer title={`Đối tác ${selected.name}`} onClose={() => setSelected(null)}>
          <div className="dl">
            <div className="dl-item"><span className="k">Mã đối tác</span><span className="v mono">{selected.code}</span></div>
            <div className="dl-item"><span className="k">Tên đầy đủ</span><span className="v">{selected.name}</span></div>
            <div className="dl-item"><span className="k">Hotline hỗ trợ</span><span className="v mono">{selected.hotline || '—'}</span></div>
          </div>
        </Drawer>
      )}
    </>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<Layout />}>
        <Route index element={<Dashboard />} />
        <Route path="policies" element={<Policies />} />
        <Route path="claims" element={<ClaimsPage />} />
        <Route path="insurers" element={<Insurers />} />
      </Route>
    </Routes>
  )
}
