import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { api, fmtMoney } from './api'
import { CommandPalette, EnterpriseBarChart, EnterpriseDonutChart, Icon } from './components/EnterprisePrimitives'
import { Tt78XmlModal } from './components/Tt78XmlModal'
import { Badge, Flash, Toast } from './components/UiShared'
import { VinaCopilotDrawer } from './vinacore-ui/components/VinaCopilotDrawer.jsx'
import { VinaConsentCheckbox, submitVinaConsent } from './vinacore-ui/components/VinaConsentCheckbox.jsx'
import { VinaSkyTopbar } from './vinacore-ui/components/VinaSkyTopbar.jsx'
import { VinaLanguageSwitcher, VinaNotifBell, VinaPageExportProvider, VinaRowDetailHost, VinaWorkflowMap, useVinaI18n, useVinaPageExport, useVinaPageExportContext } from './vinacore-ui/index.js'
import { ClaimsPage } from './pages/ClaimsPage'
import { ClaimDetailPage } from './pages/ClaimDetailPage'
import { DashboardPage } from './pages/DashboardPage'
import { EndorsementsPage } from './pages/EndorsementsPage'
import { EndorsementDetailPage } from './pages/EndorsementDetailPage'
import { FinancePage } from './pages/FinancePage'
import { InsurersPage } from './pages/InsurersPage'
import { MastersPage } from './pages/MastersPage'
import { OrgsPage } from './pages/OrgsPage'
import { PoliciesPage } from './pages/PoliciesPage'
import { PolicyDetailPage } from './pages/PolicyDetailPage'
import { QuotesPage } from './pages/QuotesPage'
import { QuoteDetailPage } from './pages/QuoteDetailPage'
import { RenewalsPage } from './pages/RenewalsPage'
import { RenewalDetailPage } from './pages/RenewalDetailPage'
import { ReportsPage } from './pages/ReportsPage'

const MODULES = [
  { key: 'overview', label: 'Tổng quan', icon: 'dashboard', defaultTo: '/', items: [
    { to: '/', label: 'Bảng điều hành Bảo hiểm', icon: 'dashboard', end: true }
  ]},
  { key: 'policies', label: 'Khai thác', icon: 'shield', defaultTo: '/policies', items: [
    { to: '/quotes', label: 'Báo giá Đa hãng & Tra cứu Xe', icon: 'search', end: true },
    { to: '/policies', label: 'Danh sách Hợp đồng & Thu phí', icon: 'shield', end: true },
    { to: '/endorsements', label: 'Sửa đổi bổ sung (SĐBS)', icon: 'edit', end: true },
    { to: '/renewals', label: 'Hàng đợi Tái tục (30/60N)', icon: 'refresh', end: true }
  ]},
  { key: 'claims', label: 'Bồi thường', icon: 'alert', defaultTo: '/claims', items: [
    { to: '/claims', label: 'Giám định & Chi trả 5 bước', icon: 'alert', end: true }
  ]},
  { key: 'finance', label: 'Tài chính', icon: 'fileCheck', defaultTo: '/finance', items: [
    { to: '/finance', label: 'Hoa hồng TT67 & Bordereaux', icon: 'fileCheck', end: true }
  ]},
  { key: 'masters', label: 'Danh mục', icon: 'users', defaultTo: '/insurers', items: [
    { to: '/insurers', label: 'Công ty Bảo hiểm liên kết', icon: 'users', end: true },
    { to: '/masters/customers', label: 'Khách hàng / Chủ xe (KYC)', icon: 'users', end: true },
    { to: '/masters/vehicles', label: 'Phương tiện & Số khung VIN', icon: 'shield', end: true },
    { to: '/masters/tariffs', label: 'Sản phẩm & Biểu phí NĐ67', icon: 'barChart', end: true },
    { to: '/masters/riders', label: 'Điều khoản Bổ sung (ĐKBS)', icon: 'fileCheck', end: true },
    { to: '/masters/agents', label: 'Tư vấn viên & CCĐL BTC', icon: 'users', end: true },
    { to: '/masters/garages', label: 'Gara Bảo lãnh MiniService', icon: 'building', end: true },
    { to: '/masters/banks', label: 'Ngân hàng Thụ hưởng', icon: 'building', end: true },
    { to: '/masters/commission-schemes', label: 'Biểu Hoa hồng TT67', icon: 'fileCheck', end: true },
    { to: '/masters/audit', label: 'Nhật ký Audit & Outbox', icon: 'alert', end: true },
    { to: '/orgs', label: 'Tổ chức / Chi nhánh', icon: 'building', end: true }
  ]},
  { key: 'reports', label: 'Báo cáo & Phân tích', icon: 'barChart', defaultTo: '/reports', items: [
    { to: '/reports', label: '8 Báo cáo phân tích & Pháp lý TT67', icon: 'barChart', end: true }
  ]}
]

const SIDEBAR_GROUPS = [
  { group: 'Tiếp nhận & Tính phí', items: [
    { path: '/', label: 'Bảng điều hành Bảo hiểm', icon: 'dashboard' },
    { path: '/masters/customers', label: 'Khách hàng / Chủ xe (KYC)', icon: 'users' },
    { path: '/masters/vehicles', label: 'Phương tiện & Số khung VIN', icon: 'shield' },
    { path: '/quotes', label: 'Báo giá Đa hãng & Định phí NĐ67', icon: 'search' },
    { path: '/masters/tariffs', label: 'Sản phẩm & Biểu phí NĐ67', icon: 'barChart' }
  ]},
  { group: 'Thẩm định & Thu phí', items: [
    { path: '/policies', label: 'Hợp đồng BH, Thẩm định & Cấp đơn', icon: 'shield' },
    { path: '/finance', label: 'Thu phí, Hoa hồng TT67 & Bordereaux', icon: 'fileCheck' },
    { path: '/masters/commission-schemes', label: 'Biểu Hoa hồng TT67', icon: 'fileCheck' },
    { path: '/masters/riders', label: 'Điều khoản Bổ sung (ĐKBS)', icon: 'fileCheck' }
  ]},
  { group: 'Bồi thường & Báo cáo', items: [
    { path: '/endorsements', label: 'Sửa đổi bổ sung (SĐBS)', icon: 'edit' },
    { path: '/renewals', label: 'Hàng đợi Tái tục (30/60N)', icon: 'refresh' },
    { path: '/claims', label: 'Giám định & Chi trả 5 bước', icon: 'alert' },
    { path: '/reports', label: '8 Báo cáo, Tỷ lệ bồi thường & TT67', icon: 'barChart' }
  ]},
  { group: 'Đối tác & Quản trị', items: [
    { path: '/insurers', label: 'Công ty Bảo hiểm đối tác', icon: 'users' },
    { path: '/masters/agents', label: 'Tư vấn viên & CCĐL BTC', icon: 'users' },
    { path: '/masters/garages', label: 'Xưởng Gara Bảo lãnh', icon: 'building' },
    { path: '/masters/banks', label: 'Ngân hàng Thụ hưởng', icon: 'building' },
    { path: '/masters/audit', label: 'Nhật ký Audit & Outbox', icon: 'alert' },
    { path: '/orgs', label: 'Tổ chức / Chi nhánh', icon: 'building' }
  ]}
]

export default function App() {
  return (
    <VinaPageExportProvider>
      <AppShell />
    </VinaPageExportProvider>
  )
}

function AppShell() {
  const loc = useLocation()
  const nav = useNavigate()
  const [ssoError, setSsoError] = useState(() => {
    try { return new URLSearchParams(window.location.search).get('sso_error') || '' } catch { return '' }
  })
  const [cmdOpen, setCmdOpen] = useState(false)
  const [xmlOpen, setXmlOpen] = useState(false)
  const { t } = useVinaI18n()
  const [consentOpen, setConsentOpen] = useState(false)
  const [cName, setCName] = useState('Tư vấn Bảo hiểm')
  const [cEmail, setCEmail] = useState('advisor@miniinsurance.vn')
  const [cTier1, setCTier1] = useState(false)
  const [cTier2, setCTier2] = useState(true)
  const [cBusy, setCBusy] = useState(false)
  const [exporting, setExporting] = useState(false)
  const [exportingPdf, setExportingPdf] = useState(false)
  const [topErr, setTopErr] = useState('')
  const [toast, setToast] = useState(null)
  const [orgs, setOrgs] = useState([])
  const [orgVersion, setOrgVersion] = useState(0)
  const [session, setSession] = useState({
    authenticated: false,
    checked: false,
    name: null,
    email: null,
    tenant: null,
    roles: [],
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: 'https://minisso-pw2f.onrender.com/register',
    ssoPortalUrl: 'https://minisso-pw2f.onrender.com/portal'
  })
  const consentDownOnBackdrop = useRef(false)
  const { exportConfig } = useVinaPageExportContext()

  const notify = useCallback((ok, text) => {
    setToast({ ok, text })
    setTimeout(() => setToast(t => (t && t.text === text ? null : t)), 4200)
  }, [])

  const fetchSession = useCallback(async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' })
      if (r.ok) {
        const data = await r.json()
        setSession(prev => ({ ...prev, ...data, checked: true }))
        return
      }
    } catch { /* ignore */ }
    setSession(prev => ({ ...prev, checked: true }))
  }, [])

  useEffect(() => { fetchSession() }, [fetchSession])

  const startSsoLogin = useCallback(() => {
    const returnTo = `${window.location.pathname}${window.location.search}${window.location.hash}`
    const base = session?.ssoLoginUrl || '/api/auth/sso/login'
    window.location.assign(`${base}?returnTo=${encodeURIComponent(returnTo)}`)
  }, [session?.ssoLoginUrl])

  useEffect(() => {
    if (!ssoError) return
    try {
      const url = new URL(window.location.href)
      url.searchParams.delete('sso_error')
      window.history.replaceState(null, '', `${url.pathname}${url.search}${url.hash}`)
    } catch { /* ignore */ }
  }, [ssoError])

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1'
        } catch {
          return false
        }
      })()
  )

  useEffect(() => {
    if (session.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried') } catch (err) { console.warn('[App] Không xóa được cờ SSO retry:', err) }
      return
    }
    if (!session.checked) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch (err) { console.warn('[App] Không lưu được cờ SSO retry:', err) }
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch (err) {
      console.warn('[App] Không truy cập được sessionStorage cho SSO retry:', err)
    }
  }, [session.checked, session.authenticated, ssoError, startSsoLogin])

  const handleLogout = async () => {
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch { /* ignore */ }
    setSession(prev => ({ ...prev, authenticated: false, name: null, email: null, tenant: null, roles: [] }))
    if (ssoLogoutUrl) window.location.assign(ssoLogoutUrl)
  }

  const loadOrgs = useCallback(() => {
    api.orgs().then(r => {
      const list = Array.isArray(r.data) ? r.data : r.data.items || []
      setOrgs(list)
    }).catch(() => {})
  }, [])

  useEffect(() => { if (session.authenticated) loadOrgs() }, [session.authenticated, loadOrgs, orgVersion])

  const handleSwitchOrg = async (orgId) => {
    try {
      const r = await api.switchOrg({ orgId })
      notify(true, `Đã chuyển sang tổ chức: ${r.data.name}`)
      setOrgVersion(v => v + 1)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const handleExportWorkbook = async () => {
    setExporting(true)
    setTopErr('')
    try {
      if (typeof exportConfig?.onExportExcel !== 'function') return
      await exportConfig.onExportExcel()
      notify(true, `Đã tải xuống Excel (.xlsx): ${exportConfig?.title || 'MiniInsurance'}.`)
    } catch (e) {
      setTopErr(e.message || 'Không thể xuất Excel.')
      notify(false, e.message || 'Không thể xuất Excel.')
    } finally {
      setExporting(false)
    }
  }

  const handleExportPdf = async () => {
    setExportingPdf(true)
    setTopErr('')
    try {
      if (typeof exportConfig?.onExportPdf !== 'function') return
      await exportConfig.onExportPdf()
      notify(true, `Đã tải xuống PDF (.pdf): ${exportConfig?.title || 'MiniInsurance'}.`)
    } catch (e) {
      setTopErr(e.message || 'Không thể xuất PDF.')
      notify(false, e.message || 'Không thể xuất PDF.')
    } finally {
      setExportingPdf(false)
    }
  }

  const activeMod = useMemo(() => {
    for (const m of MODULES) {
      if (m.defaultTo === loc.pathname || m.items.some(it => it.to === loc.pathname)) return m
    }
    if (loc.pathname.startsWith('/policies') || loc.pathname.startsWith('/quotes') || loc.pathname.startsWith('/endorsements') || loc.pathname.startsWith('/renewals')) return MODULES.find(m => m.key === 'policies') || MODULES[0]
    if (loc.pathname.startsWith('/claims')) return MODULES.find(m => m.key === 'claims') || MODULES[0]
    if (loc.pathname.startsWith('/masters')) return MODULES.find(m => m.key === 'masters') || MODULES[0]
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

  const commandItems = useMemo(() =>
    SIDEBAR_GROUPS.flatMap(g => g.items.map(it => ({ ...it, group: g.group }))), [])

  const skyGroups = useMemo(() => {
    return SIDEBAR_GROUPS.map((grp, idx) => ({
      id: `ins-grp-${idx}`,
      label: grp.group,
      items: grp.items.map(it => ({
        id: it.path,
        label: it.label,
        to: it.path,
        end: it.path === '/',
        active: it.path === '/' ? loc.pathname === '/' : (loc.pathname === it.path || loc.pathname.startsWith(`${it.path}/`))
      }))
    }))
  }, [loc.pathname])

  const activeItem = useMemo(() => {
    const exact = commandItems.find(it => it.path === loc.pathname)
    if (exact) return exact
    if (loc.pathname === '/policies/new') return { label: 'Cấp Hợp đồng BH mới' }
    if (loc.pathname.startsWith('/policies/')) return { label: 'Chi tiết Hợp đồng Bảo hiểm' }
    if (loc.pathname.startsWith('/quotes/')) return { label: 'Chi tiết Báo giá Đa hãng' }
    if (loc.pathname.startsWith('/endorsements/')) return { label: 'Chi tiết Phụ lục SĐBS' }
    if (loc.pathname.startsWith('/renewals/')) return { label: 'Chi tiết Hồ sơ Tái tục' }
    if (loc.pathname === '/claims/new') return { label: 'Khai báo FNOL mới' }
    if (loc.pathname.startsWith('/claims/')) return { label: 'Chi tiết Hồ sơ Bồi thường' }
    return activeMod.items[0]
  }, [commandItems, loc.pathname, activeMod])
  const currentOrg = orgs.find(o => o.isCurrent) || orgs[0]

  const NO_EXPORT_PATHS = ['/orgs']
  const exportAllowed = !NO_EXPORT_PATHS.some(p => loc.pathname === p || loc.pathname.startsWith(`${p}/`))
  const hasExcel = exportAllowed && typeof exportConfig?.onExportExcel === 'function'
  const hasPdf = exportAllowed && typeof exportConfig?.onExportPdf === 'function'

  if (!session.checked || (!session.authenticated && (!ssoError || ssoRetrying))) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 24, textAlign: 'center' }}>
        <div>Đang đồng bộ phiên đăng nhập tập trung MiniSSO...</div>
      </div>
    )
  }

  if (!session.authenticated) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', padding: 24 }}>
        <div className="card" style={{ maxWidth: 420, width: '100%', textAlign: 'center', marginBottom: 0 }}>
          <h3 className="card-title" style={{ marginBottom: 8 }}>MiniInsurance</h3>
          <p className="muted" style={{ marginBottom: 14 }}>Phiên đăng nhập MiniSSO chưa hợp lệ ({ssoError}). Vui lòng đăng nhập lại.</p>
          <div style={{ display: 'grid', gap: 10 }}>
            <button type="button" className="btn" onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div className="vsky-shell">
      <VinaRowDetailHost />
      <VinaSkyTopbar
        brandName="MiniInsurance"
        brandSub="Bảo hiểm Xe"
        brandMark="MI"
        onBrandClick={() => nav('/')}
        groups={skyGroups}
        onNavigate={(item) => item?.to && nav(item.to)}
        showAppSwitcher={true}
        rightSlot={
          <>
            <VinaNotifBell />
            <VinaLanguageSwitcher />
            {orgs.length > 0 && (
              <select
                className="vc-org-select"
                aria-label="Chọn tổ chức làm việc"
                title={currentOrg?.name || ''}
                value={currentOrg?.id || ''}
                onChange={(e) => handleSwitchOrg(e.target.value)}
              >
                {orgs.map(o => <option key={o.id} value={o.id}>{o.name}</option>)}
              </select>
            )}
            <button type="button" className="vc-top-btn" onClick={() => setCmdOpen(true)} title="Tìm nhanh (Ctrl+K)">
              <Icon name="search" size={14} /><span className="vc-kbd">Ctrl+K</span>
            </button>
            <span className="vc-top-btn vc-user-pill" style={{ cursor: 'default' }} title={[session.name, session.email, session.tenant].filter(Boolean).join(' · ')}>
              <span className="vc-user-name">{session.name || session.email || 'Tài khoản'}</span>
            </span>
            <button type="button" className="vc-top-btn" onClick={handleLogout}>
              Đăng xuất
            </button>
          </>
        }
      />

      <main className="vsky-main">
        <div className="vc-subbar">
          <div className="breadcrumb"><span>{activeMod.label}</span><span>/</span><strong>{activeItem.label}</strong></div>
          <div className="row">
            {hasExcel && (
              <button type="button" className="btn ghost xs" disabled={exporting} onClick={handleExportWorkbook} title={`Xuất Excel (.xlsx) · ${exportConfig?.title || activeItem.label}`}>
                <Icon name="fileCheck" size={13} /><span>{exporting ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}</span>
              </button>
            )}
            {hasPdf && (
              <button type="button" className="btn ghost xs" disabled={exportingPdf} onClick={handleExportPdf} title={`In / Tải PDF · ${exportConfig?.title || activeItem.label}`}>
                <Icon name="printer" size={13} /><span>{exportingPdf ? 'Đang tạo...' : 'In / Tải PDF'}</span>
              </button>
            )}
            {(hasExcel || hasPdf) && (
              <button type="button" className="btn ghost xs" onClick={() => setXmlOpen(true)}>
                <Icon name="fileCheck" size={13} /><span>XML TT78 / Hilo</span>
              </button>
            )}
            {currentOrg && <Badge text={`Tổ chức: ${currentOrg.name}`} css="primary" />}
            <button type="button" className="btn ghost xs" onClick={() => setConsentOpen(true)} title="Quyền riêng tư tự nguyện NĐ 13/2023">NĐ 13/2023</button>
            <a className="btn ghost xs" href={session.ssoPortalUrl || 'https://minisso-pw2f.onrender.com/portal'} target="_blank" rel="noreferrer">Portal ↗</a>
          </div>
        </div>
        <div className="content-body">
          {topErr && <Flash msg={{ ok: false, text: topErr }} onClose={() => setTopErr('')} />}
          <Routes key={orgVersion}>
            <Route path="/" element={<DashboardPage notify={notify} />} />
            <Route path="/quotes" element={<QuotesPage notify={notify} />} />
            <Route path="/quotes/:id" element={<QuoteDetailPage notify={notify} />} />
            <Route path="/policies" element={<PoliciesPage notify={notify} />} />
            <Route path="/policies/new" element={<PolicyDetailPage notify={notify} />} />
            <Route path="/policies/:id" element={<PolicyDetailPage notify={notify} />} />
            <Route path="/endorsements" element={<EndorsementsPage notify={notify} />} />
            <Route path="/endorsements/:id" element={<EndorsementDetailPage notify={notify} />} />
            <Route path="/renewals" element={<RenewalsPage notify={notify} />} />
            <Route path="/renewals/:id" element={<RenewalDetailPage notify={notify} />} />
            <Route path="/claims" element={<ClaimsPage notify={notify} />} />
            <Route path="/claims/new" element={<ClaimDetailPage notify={notify} />} />
            <Route path="/claims/:id" element={<ClaimDetailPage notify={notify} />} />
            <Route path="/finance" element={<FinancePage notify={notify} />} />
            <Route path="/insurers" element={<InsurersPage notify={notify} />} />
            <Route path="/masters/:resource" element={<MastersPage notify={notify} />} />
            <Route path="/reports" element={<ReportsPage notify={notify} />} />
            <Route path="/orgs" element={<OrgsPage notify={notify} onOrgSwitched={() => setOrgVersion(v => v + 1)} />} />
          </Routes>
        </div>
      </main>
      <CommandPalette open={cmdOpen} onClose={() => setCmdOpen(false)} items={commandItems} onNavigate={(p) => nav(p)} />
      {xmlOpen && <Tt78XmlModal receiptId={0} onClose={() => setXmlOpen(false)} notify={notify} />}

      {consentOpen && (
        <div
          className="vc-modal-backdrop"
          role="dialog"
          aria-modal="true"
          onMouseDown={(e) => { consentDownOnBackdrop.current = e.target === e.currentTarget }}
          onClick={(e) => {
            if (consentDownOnBackdrop.current && e.target === e.currentTarget) setConsentOpen(false)
            consentDownOnBackdrop.current = false
          }}
        >
          <div className="vc-modal">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <h3 style={{ margin: 0, fontSize: 16 }}>{t('consent.modal_title', 'Đồng thuận Dữ liệu Cá nhân NĐ 13/2023')}</h3>
              <button type="button" className="vc-btn" onClick={() => setConsentOpen(false)}>{t('common.close', 'Đóng')}</button>
            </div>
            <div className="form-grid" style={{ marginBottom: 10 }}>
              <div><label>Họ và tên *</label><input value={cName} onChange={e => setCName(e.target.value)} /></div>
              <div><label>Email *</label><input type="email" value={cEmail} onChange={e => setCEmail(e.target.value)} /></div>
            </div>
            <VinaConsentCheckbox
              consentProfileAndLogin={cTier1}
              consentPreferencesAndAiHistory={cTier2}
              onChangeTier1={setCTier1}
              onChangeTier2={setCTier2}
              showError={!cTier1}
              disabled={cBusy}
            />
            <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, marginTop: 14, flexWrap: 'wrap' }}>
              <a className="vc-btn" href="/api/v1/consent/export?download=1" target="_blank" rel="noreferrer">
                {t('consent.download', 'Tải bản sao JSON')}
              </a>
              <button
                type="button"
                className="vc-btn vc-btn-primary"
                disabled={cBusy || !cTier1}
                onClick={async () => {
                  setCBusy(true)
                  try {
                    await submitVinaConsent('', {
                      email: cEmail,
                      fullName: cName,
                      role: 'Tư vấn BH',
                      systemCode: 'MiniInsurance',
                      consentProfileAndLogin: cTier1,
                      consentPreferencesAndAiHistory: cTier2
                    })
                    notify(true, t('consent.saved', 'Đã ghi nhận đồng thuận NĐ 13/2023.'))
                    setConsentOpen(false)
                  } catch (ex) {
                    notify(false, ex.message)
                  } finally {
                    setCBusy(false)
                  }
                }}
              >
                {cBusy ? t('common.saving', 'Đang lưu...') : t('consent.confirm', 'Xác nhận lưu đồng thuận')}
              </button>
            </div>
          </div>
        </div>
      )}

      <VinaCopilotDrawer
        botName="InsuranceCopilot"
        roleLabel="Tư vấn BH · Giám định viên"
        providerLabel="Gemini 3.5 Flash · Hybrid AI"
        ssoLoginUrl="/api/auth/sso/login"
        suggestedPrompts={[
          'Tính phí bảo hiểm vật chất xe 850 triệu có thủy kích',
          'Danh sách hợp đồng sắp hết hạn tái tục 30 ngày',
          'Tạo báo giá bảo hiểm cho anh Minh 0905111222 biển số 30K-668.88',
          'Mở hồ sơ bồi thường cho xe 30K-888.66'
        ]}
        welcomeMessage="Xin chào! Tôi là InsuranceCopilot của MiniInsurance. Tôi có thể tính phí Vật chất & TNDS NĐ 67/2023, liệt kê đơn sắp tái tục 30 ngày, lập báo giá hoặc mở hồ sơ bồi thường."
        onActionConfirmed={(data) => {
          if (data?.entityCode) {
            notify(true, `InsuranceCopilot đã thực thi (${data.entityCode}).`)
            setOrgVersion(v => v + 1)
          }
        }}
      />

      <Toast toast={toast} onClose={() => setToast(null)} />
    </div>
  )
}
