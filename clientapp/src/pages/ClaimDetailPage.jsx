import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtDateInput, fmtMoney } from '../api'
import { Icon, WorkflowStepper } from '../components/EnterprisePrimitives'
import { Badge, Flash } from '../components/UiShared'
import { VinaImageLightbox, VinaImageUploader, useVinaPageExport } from '../vinacore-ui/index.js'

function splitMediaList(raw = '') {
  const s = String(raw || '').trim()
  if (!s) return []
  return s.split(/(?:\r?\n|;\s*(?=https?:|data:|\/)|,\s*(?=https?:|data:|\/))/i).map(x => x.trim()).filter(Boolean)
}

function isVideoMediaSrc(src = '') {
  const s = String(src || '').trim()
  return /^data:video\//i.test(s) || /\.(mp4|webm|mov|m4v)(\?|$)/i.test(s)
}

function isPdfMediaSrc(src = '') {
  const s = String(src || '').trim()
  return /^data:application\/pdf/i.test(s) || /\.pdf(\?|$)/i.test(s)
}

const CLAIM_STEPS = [
  '1. FNOL',
  '2. Giám định',
  '3. Báo giá Xưởng',
  '4. Duyệt L1/L2 & Giải chấp',
  '5. Giải ngân & Thế quyền'
]

const CLAIM_TABS = [
  { key: 'fnol', label: '1. FNOL & Giám định Hiện trường' },
  { key: 'estimate', label: '2. Bảng kê Báo giá Gara (Estimate Items)' },
  { key: 'approval', label: '3. Phê duyệt L1/L2 & Giải chấp Ngân hàng (Lienholder)' },
  { key: 'payout', label: '4. Giải ngân & Hóa đơn Gara VAT' },
  { key: 'subrogation', label: '5. Thế quyền (Subrogation) & Nhật ký Audit' }
]

function claimStepIdx(status) {
  switch (status) {
    case 0: return 0
    case 4: return 1
    case 5: return 2
    case 1: return 3
    case 3: return 4
    default: return 0
  }
}

function makeEvidenceSvg(title, plate, tag, accent = '#00703c') {
  const esc = (s) => String(s || '').replace(/[<>&"']/g, ch => ({ '<': '&lt;', '>': '&gt;', '&': '&amp;', '"': '&quot;', "'": '&#39;' }[ch]))
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="640" height="480" viewBox="0 0 640 480">
    <defs>
      <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
        <stop offset="0%" stop-color="#f8fafc"/>
        <stop offset="100%" stop-color="#e2e8f0"/>
      </linearGradient>
    </defs>
    <rect width="640" height="480" fill="url(#g)"/>
    <rect x="24" y="24" width="592" height="432" rx="18" fill="#ffffff" stroke="${accent}" stroke-width="3"/>
    <rect x="44" y="44" width="168" height="32" rx="8" fill="${accent}"/>
    <text x="128" y="65" text-anchor="middle" fill="#ffffff" font-family="Segoe UI, Arial, sans-serif" font-size="14" font-weight="700">${esc(tag)}</text>
    <g transform="translate(170,130)" fill="none" stroke="${accent}" stroke-width="5" stroke-linecap="round" stroke-linejoin="round">
      <rect x="20" y="75" width="260" height="90" rx="18" fill="#ecfdf5"/>
      <path d="M55 75 L95 25 L205 25 L245 75" fill="#d1fae5"/>
      <circle cx="80" cy="165" r="24" fill="#ffffff"/>
      <circle cx="220" cy="165" r="24" fill="#ffffff"/>
      <line x1="125" y1="45" x2="175" y2="45" stroke="#059669" stroke-width="4"/>
    </g>
    <text x="320" y="365" text-anchor="middle" fill="#0f172a" font-family="Segoe UI, Arial, sans-serif" font-size="22" font-weight="800">${esc(title)}</text>
    <text x="320" y="398" text-anchor="middle" fill="#475569" font-family="Consolas, monospace" font-size="16" font-weight="700">Biển số: ${esc(plate)} · Hồ sơ hiện trường MiniInsurance</text>
    <text x="320" y="428" text-anchor="middle" fill="#64748b" font-family="Segoe UI, Arial, sans-serif" font-size="13">Ảnh xác thực hiện trường — Bấm để phóng to 100% / 150% / 200%</text>
  </svg>`
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`
}

function CreateClaimWorkspace({ notify }) {
  const nav = useNavigate()
  const [searchParams] = useSearchParams()
  const prePolicyId = searchParams.get('policyId') || ''

  const [policies, setPolicies] = useState([])
  const [garages, setGarages] = useState([])
  const [policyId, setPolicyId] = useState(prePolicyId)
  const [incidentDate, setIncidentDate] = useState(new Date().toISOString().slice(0, 10))
  const [garageName, setGarageName] = useState('')
  const [claimAmount, setClaimAmount] = useState('')
  const [description, setDescription] = useState('')
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')

  useVinaPageExport({
    screenKey: 'ins-claim-new',
    title: 'Khai báo Hồ sơ Bồi thường (FNOL)',
    onExportExcel: () => api.exportWorkbook(),
    onExportPdf: () => api.exportSummaryPdf()
  })

  useEffect(() => {
    Promise.allSettled([
      api.policies({ page: 1, pageSize: 100 }),
      api.masterList('garages', { page: 1, pageSize: 100 })
    ]).then(([polR, garR]) => {
      if (polR.status === 'fulfilled') {
        const list = polR.value.data?.items || []
        const activeFirst = [...list].sort((a, b) => (a.status === 1 ? -1 : 1) - (b.status === 1 ? -1 : 1))
        setPolicies(activeFirst)
        if (!prePolicyId && activeFirst[0]) setPolicyId(String(activeFirst[0].id))
      }
      if (garR.status === 'fulfilled') {
        const gList = garR.value.data?.items || []
        setGarages(gList)
        if (gList[0]) setGarageName(gList[0].name)
      }
    })
  }, [prePolicyId])

  const selectedPolicy = useMemo(() => policies.find(p => String(p.id) === String(policyId)) || null, [policies, policyId])

  const submit = async (e) => {
    e?.preventDefault()
    setErr('')
    if (!policyId) return setErr('Vui lòng chọn Hợp đồng Bảo hiểm cần khai báo bồi thường.')
    if (!description.trim()) return setErr('Vui lòng nhập mô tả diễn biến sự cố & vị trí tổn thất.')
    if (Number(claimAmount) <= 0) return setErr('Số tiền yêu cầu bồi thường phải lớn hơn 0.')

    setBusy(true)
    try {
      const r = await api.fileClaim(Number(policyId), {
        incidentDate,
        description: description.trim(),
        claimAmount: Number(claimAmount),
        garageName: garageName?.trim() || null
      })
      notify(true, 'Đã tiếp nhận hồ sơ bồi thường FNOL mới!')
      nav(`/claims/${r.data.id}`)
    } catch (ex) {
      setErr(ex.message)
      notify(false, ex.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="ws-page">
      <div className="ws-header">
        <div className="ws-breadcrumb-row">
          <div className="ws-breadcrumb">
            <Link to="/">MiniInsurance</Link>
            <span>/</span>
            <Link to="/claims">Hồ sơ Bồi thường</Link>
            <span>/</span>
            <strong>Khai báo FNOL mới</strong>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => nav('/claims')}>
            ← Quay lại danh sách
          </button>
        </div>
        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span>Tiếp nhận Khai báo Tổn thất (FNOL)</span>
              <Badge text="Bước 1 / 5 Quy trình Bồi thường" css="warning" />
            </h1>
            <div className="ws-subtitle">
              Chọn Hợp đồng Bảo hiểm đang hiệu lực, Gara bảo lãnh tiếp nhận &amp; khởi tạo hồ sơ giám định hiện trường.
            </div>
          </div>
          <div className="ws-actions">
            <button type="button" className="btn sm" disabled={busy} onClick={submit}>
              {busy ? 'Đang tạo hồ sơ...' : '+ Khởi tạo Hồ sơ FNOL'}
            </button>
          </div>
        </div>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}

      <form onSubmit={submit} className="ws-grid-main-side">
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h3 className="card-title">Thông tin Khai báo Tổn thất Ban đầu (FNOL)</h3>
            <span className="muted">Kiểm tra hiệu lực hợp đồng tự động</span>
          </div>
          <div className="form-grid">
            <div style={{ gridColumn: '1 / -1' }}>
              <label>Hợp đồng Bảo hiểm *</label>
              <select value={policyId} onChange={e => setPolicyId(e.target.value)} required>
                <option value="">-- Chọn hợp đồng bảo hiểm --</option>
                {policies.map(p => (
                  <option key={p.id} value={p.id}>
                    {p.code} · {p.vehiclePlate} · {p.customerName} ({p.statusText} · STBH {fmtMoney(p.sumInsured)})
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label>Ngày xảy ra sự cố *</label>
              <input type="date" value={incidentDate} onChange={e => setIncidentDate(e.target.value)} required />
            </div>
            <div>
              <label>Số tiền ước tính / yêu cầu (₫) *</label>
              <input type="number" min="100000" value={claimAmount} onChange={e => setClaimAmount(e.target.value)} placeholder="18500000" required />
            </div>
            <div>
              <label>Chọn Gara bảo lãnh (Master Gara)</label>
              <select value={garages.some(g => g.name === garageName) ? garageName : ''} onChange={e => setGarageName(e.target.value)}>
                <option value="">-- Chọn từ danh sách Gara --</option>
                {garages.map(g => <option key={g.id} value={g.name}>{g.garageCode} · {g.name} ({g.garageTier})</option>)}
              </select>
            </div>
            <div>
              <label>Tên Gara / Xưởng tiếp nhận</label>
              <input value={garageName} onChange={e => setGarageName(e.target.value)} placeholder="VD: MiniService Cầu Giấy" />
            </div>
            <div style={{ gridColumn: '1 / -1' }}>
              <label>Mô tả diễn biến sự cố &amp; hạng mục hư hỏng *</label>
              <textarea
                rows={4}
                required
                value={description}
                onChange={e => setDescription(e.target.value)}
                placeholder="VD: Va chạm cản trước và cụm đèn pha bên phụ tại ngã tư Lê Văn Lương, xe đã đưa vào xưởng giám định..."
              />
            </div>
          </div>
          <div className="row" style={{ marginTop: 14 }}>
            <button type="submit" className="btn sm" disabled={busy}>
              {busy ? 'Đang tạo hồ sơ...' : '+ Xác nhận Tiếp nhận FNOL'}
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav('/claims')}>Hủy</button>
          </div>
        </div>

        <aside className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h3 className="card-title">Hợp đồng đang chọn</h3>
            {selectedPolicy && <Badge text={selectedPolicy.statusText} css={selectedPolicy.statusCss} />}
          </div>
          {selectedPolicy ? (
            <>
              <div className="dl">
                <div className="dl-item"><span className="k">Số HĐ</span><span className="v mono">{selectedPolicy.code}</span></div>
                <div className="dl-item"><span className="k">Chủ xe</span><span className="v">{selectedPolicy.customerName}</span></div>
                <div className="dl-item"><span className="k">Biển số / Dòng xe</span><span className="v"><span className="mono">{selectedPolicy.vehiclePlate}</span> · {selectedPolicy.vehicleModel || '—'}</span></div>
                <div className="dl-item"><span className="k">Hãng BH</span><span className="v">{selectedPolicy.insurer}</span></div>
                <div className="dl-item"><span className="k">STBH / Mức khấu trừ</span><span className="v tnum">{fmtMoney(selectedPolicy.sumInsured)} · KT {fmtMoney(selectedPolicy.deductibleAmount)}</span></div>
                <div className="dl-item"><span className="k">Hiệu lực đến</span><span className="v">{fmtDate(selectedPolicy.endDate)}</span></div>
              </div>
              {selectedPolicy.lienholderBank && (
                <div className="ws-inline-panel warn" style={{ padding: '9px 12px' }}>
                  <strong>Thụ hưởng Ngân hàng: {selectedPolicy.lienholderBank}</strong>
                  <div className="muted">Cần chú ý quy định bảo lãnh Gara hoặc Công văn giải chấp khi giải ngân.</div>
                </div>
              )}
              {selectedPolicy.status !== 1 && (
                <div className="ws-inline-panel danger" style={{ padding: '9px 12px', marginTop: 8 }}>
                  Hợp đồng này hiện ở trạng thái <b>{selectedPolicy.statusText}</b>. Chỉ hợp đồng <b>Hiệu lực</b> mới được tiếp nhận FNOL.
                </div>
              )}
            </>
          ) : (
            <div className="muted">Hãy chọn hợp đồng bảo hiểm bên trái để kiểm tra hiệu lực, STBH và điều khoản thụ hưởng ngân hàng.</div>
          )}
        </aside>
      </form>
    </div>
  )
}

export function ClaimDetailPage({ notify }) {
  const { id } = useParams()
  const [searchParams] = useSearchParams()
  const nav = useNavigate()

  if (!id || id === 'new') {
    return <CreateClaimWorkspace notify={notify} />
  }

  return (
    <ExistingClaimWorkspace
      key={id}
      claimId={Number(id)}
      initialTab={searchParams.get('tab') || ''}
      initialEdit={searchParams.get('edit') === '1'}
      notify={notify}
      nav={nav}
    />
  )
}

function ExistingClaimWorkspace({ claimId, initialTab, initialEdit, notify, nav }) {
  const [claim, setClaim] = useState(null)
  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [activeTab, setActiveTab] = useState(CLAIM_TABS.some(t => t.key === initialTab) ? initialTab : 'fnol')
  const tabInitializedRef = useRef(Boolean(initialTab))
  const [msg, setMsg] = useState(null)

  // Master data
  const [garages, setGarages] = useState([])
  const [banks, setBanks] = useState([])
  const [auditLogs, setAuditLogs] = useState([])

  // Inline confirm panels (no nested modals)
  const [rejectPanelOpen, setRejectPanelOpen] = useState(false)
  const [rejectReason, setRejectReason] = useState('')
  const [deleteConfirmOpen, setDeleteConfirmOpen] = useState(false)

  // Tab 1: FNOL Edit & Loss Survey + Evidence Gallery
  const [editingFnol, setEditingFnol] = useState(initialEdit)
  const [fnolEdit, setFnolEdit] = useState({ incidentDate: '', description: '', claimAmount: 0, garageName: '' })
  const [surveyorName, setSurveyorName] = useState('')
  const [garageName, setGarageName] = useState('')
  const [surveyNote, setSurveyNote] = useState('')
  const [photosChecked, setPhotosChecked] = useState(true)
  const [customPhotos, setCustomPhotos] = useState([])
  const [uploadDraft, setUploadDraft] = useState('')
  const [uploadCaption, setUploadCaption] = useState('Ảnh hiện trường bổ sung')
  const [lightbox, setLightbox] = useState({ open: false, src: '', title: '', subtitle: '' })

  // Tab 2: Garage Estimate Items
  const [items, setItems] = useState([])
  const [depPct, setDepPct] = useState(0)
  const [faultPct, setFaultPct] = useState(100)
  const [deductible, setDeductible] = useState(500000)
  const [estNote, setEstNote] = useState('')

  // Tab 3: L1 / L2 Approval & Lienholder
  const [approveAmt, setApproveAmt] = useState('')
  const [approveNote, setApproveNote] = useState('')
  const [approver, setApprover] = useState('Giám định viên')
  const [approveL2, setApproveL2] = useState(false)

  // Tab 4: Payout & Garage VAT Invoice
  const [refNo, setRefNo] = useState('')
  const [payeeType, setPayeeType] = useState('Garage')
  const [payeeName, setPayeeName] = useState('')
  const [lienReleased, setLienReleased] = useState(false)
  const [lienReleaseRef, setLienReleaseRef] = useState('')
  const [repairInvoiceNo, setRepairInvoiceNo] = useState('')
  const [penaltyAmt, setPenaltyAmt] = useState(0)

  // Tab 5: Subrogation & Audit
  const [subStatus, setSubStatus] = useState('None')
  const [subExpected, setSubExpected] = useState(0)
  const [subRecovered, setSubRecovered] = useState(0)
  const [subNote, setSubNote] = useState('')
  const [showAllOrgAudit, setShowAllOrgAudit] = useState(false)

  const photoStorageKey = `miniins_claim_photos_${claimId}`

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    notify?.(ok, text)
    setTimeout(() => setMsg(prev => (prev && prev.text === text ? null : prev)), 5000)
  }, [notify])

  const load = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      const r = await api.claim(claimId)
      const c = r.data
      setClaim(c)
      setFnolEdit({
        incidentDate: fmtDateInput(c.incidentDate),
        description: c.description || '',
        claimAmount: c.claimAmount || 0,
        garageName: c.garageName || ''
      })
      setSurveyorName(c.surveyorName || 'GĐV Nguyễn Hải')
      setGarageName(c.garageName || 'MiniService Cầu Giấy')
      setSurveyNote(c.surveyNote || 'Đủ 6 ảnh hiện trường, biển số, số khung VIN & Odo')
      setPhotosChecked(Boolean(c.photosChecked))
      setDepPct(c.depreciationPct || 0)
      setFaultPct(c.faultRatioPct || 100)
      setDeductible(c.deductibleApplied ?? 500000)
      setApproveAmt(String(c.netApprovedAmount ?? c.assessedAmount ?? c.claimAmount ?? 0))
      setApproveNote(c.assessmentNote || '')
      setRefNo(c.payoutRefNo || '')
      setPayeeType(c.payeeType || 'Garage')
      setPayeeName(c.payeeName || c.garageName || '')
      setLienReleased(Boolean(c.lienholderReleased))
      setLienReleaseRef(c.lienholderReleaseRef || '')
      setRepairInvoiceNo(c.repairInvoiceNo || '')
      setPenaltyAmt(c.penaltyDeductionAmount || 0)
      setSubStatus(c.subrogationStatus || 'None')
      setSubExpected(c.subrogationExpected || 0)
      setSubRecovered(c.subrogationRecovered || 0)
      setSubNote(c.subrogationNote || '')

      if (c.estimateItems && c.estimateItems.length > 0) {
        setItems(c.estimateItems)
      } else {
        const partAmt = Math.round(Number(c.claimAmount || 0) * 0.7)
        const laborAmt = Math.max(0, Number(c.claimAmount || 0) - partAmt)
        setItems([
          { itemType: 'Phụ tùng', partName: 'Thay thế phụ tùng chính hãng (cản / đèn / thân vỏ)', quantity: 1, proposedAmount: partAmt, approvedAmount: partAmt, depreciationPct: 0, note: '' },
          { itemType: 'Nhân công', partName: 'Nhân công gò sơn & lắp đặt tiêu chuẩn', quantity: 1, proposedAmount: laborAmt, approvedAmount: laborAmt, depreciationPct: 0, note: '' }
        ])
      }

      if (!tabInitializedRef.current) {
        tabInitializedRef.current = true
        if (c.status === 4) setActiveTab('estimate')
        else if (c.status === 5) setActiveTab('approval')
        else if (c.status === 1) setActiveTab('payout')
        else if (c.status === 3) setActiveTab('payout')
        else setActiveTab('fnol')
      }
    } catch (e) {
      setLoadErr(e.message || 'Không tải được hồ sơ bồi thường.')
    } finally {
      setLoading(false)
    }
  }, [claimId])

  useEffect(() => {
    window.scrollTo(0, 0)
    window.getSelection?.()?.removeAllRanges()
    const t = setTimeout(() => window.getSelection?.()?.removeAllRanges(), 60)
    return () => clearTimeout(t)
  }, [claimId])

  useEffect(() => {
    load()
    api.masterList('garages', { page: 1, pageSize: 100 }).then(r => setGarages(r.data?.items || [])).catch(() => {})
    api.masterList('banks', { page: 1, pageSize: 100 }).then(r => setBanks(r.data?.items || [])).catch(() => {})
    api.masterList('audit-logs', { page: 1, pageSize: 100 }).then(r => setAuditLogs(r.data?.items || [])).catch(() => {})
  }, [load])

  useVinaPageExport({
    screenKey: `ins-claim-${claimId}`,
    title: claim ? `Hồ sơ Bồi thường ${claim.code} — ${claim.vehiclePlate}` : `Chi tiết Bồi thường #${claimId}`,
    onExportExcel: () => claim ? api.exportCurrentTable(
      'xlsx',
      `Bảng kê Bồi thường ${claim.code}`,
      ['Nhóm', 'Hạng mục', 'SL', 'Đề xuất (VNĐ)', 'Duyệt (VNĐ)', '% Khấu hao', 'Ghi chú'],
      items.map(it => [it.itemType, it.partName, Number(it.quantity || 1), Number(it.proposedAmount || 0), Number(it.approvedAmount || 0), Number(it.depreciationPct || 0), it.note || '']),
      `BT_${claim.code}`
    ) : api.exportWorkbook(),
    onExportPdf: () => claim ? api.previewClaimAssessment(claim.id, claim.code) : api.exportSummaryPdf()
  }, [claim, items])

  const run = async (fn, okMsg) => {
    try {
      const r = await fn()
      flash(true, r.data?.msg || okMsg || 'Thao tác thành công.')
      await load()
      api.masterList('audit-logs', { page: 1, pageSize: 100 }).then(ar => setAuditLogs(ar.data?.items || [])).catch(() => {})
      return r
    } catch (e) {
      flash(false, e.message)
      return null
    }
  }

  const estimateSummary = useMemo(() => {
    const proposedTotal = items.reduce((s, it) => s + Number(it.proposedAmount || 0), 0)
    const approvedLines = items.reduce((s, it) => s + Number(it.approvedAmount || it.proposedAmount || 0), 0)
    const partsDep = items.reduce((s, it) => {
      const a = Number(it.approvedAmount || it.proposedAmount || 0)
      const dp = Number(it.depreciationPct || (it.itemType === 'Phụ tùng' ? depPct : 0))
      return s + Math.round(a * (dp / 100))
    }, 0)
    const afterDep = Math.max(0, approvedLines - partsDep)
    const afterFault = Math.round(afterDep * (Number(faultPct || 100) / 100))
    const netBeforeSanction = Math.max(0, afterFault - Number(deductible || 0))
    const netAfterSanction = Math.max(0, netBeforeSanction - Number(penaltyAmt || 0))
    return { proposedTotal, approvedLines, partsDep, afterDep, afterFault, netBeforeSanction, netAfterSanction }
  }, [items, depPct, faultPct, deductible, penaltyAmt])

  const defaultEvidencePhotos = useMemo(() => {
    if (!claim) return []
    const plate = claim.vehiclePlate || 'N/A'
    return [
      { id: 'ev-1', title: 'Ảnh hiện trường góc trước', tag: '4 GÓC XE', sub: `Chụp ngày ${fmtDate(claim.incidentDate)}`, src: makeEvidenceSvg('Ảnh hiện trường góc trước', plate, '4 GÓC XE', '#00703c') },
      { id: 'ev-2', title: 'Vị trí va chạm & tổn thất', tag: 'TỔN THẤT', sub: claim.garageName || 'Xưởng giám định', src: makeEvidenceSvg('Vị trí va chạm & tổn thất', plate, 'TỔN THẤT', '#d97706') },
      { id: 'ev-3', title: 'Số khung VIN & Đăng kiểm', tag: 'XÁC THỰC VIN', sub: claim.surveyorName || 'GĐV hiện trường', src: makeEvidenceSvg('Số khung VIN & Đăng kiểm', plate, 'XÁC THỰC VIN', '#0284c7') },
      { id: 'ev-4', title: 'Đồng hồ Odo & Nội thất', tag: 'ODO / KYC', sub: claim.photosChecked ? 'Đã kiểm định đủ ảnh' : 'Chờ GĐV xác nhận', src: makeEvidenceSvg('Đồng hồ Odo & Nội thất', plate, 'ODO / KYC', '#059669') }
    ]
  }, [claim])

  const allEvidencePhotos = useMemo(() => [...defaultEvidencePhotos, ...customPhotos], [defaultEvidencePhotos, customPhotos])

  useEffect(() => {
    api.claimPhotos(claimId).then(r => {
      const saved = Array.isArray(r.data) ? r.data : []
      if (saved.length) { setCustomPhotos(saved); return }
      // Ảnh cũ từng chỉ nằm trong trình duyệt này: đưa lên máy chủ một lần.
      let local = []
      try { local = JSON.parse(localStorage.getItem(photoStorageKey) || '[]') } catch { local = [] }
      setCustomPhotos(local)
      if (local.length) api.saveClaimPhotos(claimId, local).then(() => localStorage.removeItem(photoStorageKey)).catch(() => {})
    }).catch(e => flash(false, `Chưa tải được ảnh hiện trường: ${e.message}`))
  }, [claimId, photoStorageKey]) // eslint-disable-line react-hooks/exhaustive-deps

  const savePhotos = async (next, okText) => {
    try {
      await api.saveClaimPhotos(claimId, next)
      setCustomPhotos(next)
      flash(true, okText)
      return true
    } catch (e) {
      flash(false, `Chưa lưu được ảnh: ${e.message}`)
      return false
    }
  }

  const addUploadedPhoto = async () => {
    if (!uploadDraft) return
    const ok = await savePhotos([...customPhotos, {
      id: `up-${Date.now()}`,
      title: uploadCaption.trim() || 'Ảnh hiện trường tải lên',
      tag: 'ẢNH TẢI LÊN',
      sub: `Tải lên ${new Date().toLocaleDateString('vi-VN')}`,
      src: uploadDraft,
      custom: true
    }], 'Đã lưu ảnh vào hồ sơ giám định.')
    if (!ok) return
    setUploadDraft('')
    setUploadCaption('Ảnh hiện trường bổ sung')
  }

  const removeCustomPhoto = (pid) => savePhotos(customPhotos.filter(x => x.id !== pid), 'Đã xóa ảnh.')

  const matchedBank = useMemo(() => {
    if (!claim?.lienholderBank) return null
    const needle = claim.lienholderBank.toLowerCase()
    return banks.find(b => b.bankName.toLowerCase().includes(needle) || needle.includes(b.bankCode.toLowerCase())) || null
  }, [banks, claim])

  const filteredAudits = useMemo(() => {
    if (!claim) return []
    const matched = auditLogs.filter(a =>
      (a.entityName?.toLowerCase().includes('claim') && String(a.entityId) === String(claim.id))
      || (a.summary && a.summary.includes(claim.code))
    )
    return showAllOrgAudit ? auditLogs.slice(0, 30) : matched
  }, [auditLogs, claim, showAllOrgAudit])

  const updateLine = (idx, key, val) => setItems(prev => prev.map((it, i) => i === idx ? { ...it, [key]: val } : it))
  const addLine = () => setItems(prev => [...prev, { itemType: 'Phụ tùng', partName: '', quantity: 1, proposedAmount: 0, approvedAmount: 0, depreciationPct: 0, note: '' }])
  const removeLine = (idx) => setItems(prev => prev.filter((_, i) => i !== idx))

  if (loading && !claim) {
    return (
      <div className="ws-page">
        <div className="card"><span className="muted">Đang tải không gian Hồ sơ Bồi thường #{claimId}...</span></div>
      </div>
    )
  }

  if (loadErr || !claim) {
    return (
      <div className="ws-page">
        <div className="card">
          <Flash msg={{ ok: false, text: loadErr || 'Không tìm thấy hồ sơ bồi thường.' }} />
          <button type="button" className="btn ghost sm" onClick={() => nav('/claims')}>← Quay lại danh sách Bồi thường</button>
        </div>
      </div>
    )
  }

  const netVal = claim.netApprovedAmount ?? claim.assessedAmount
  const needsL2 = Number(approveAmt || netVal || claim.claimAmount) > 30000000
  const hasBankLock = Boolean(claim.lienholderBank) && payeeType === 'Customer' && !lienReleased
  const recoveryPct = subExpected > 0 ? Math.min(100, Math.round((Number(subRecovered || 0) / Number(subExpected)) * 100)) : 0

  return (
    <div className="ws-page">
      {/* HEADER + BREADCRUMB + 5-STEP HORIZONTAL STEPPER */}
      <div className="ws-header">
        <div className="ws-breadcrumb-row">
          <div className="ws-breadcrumb">
            <Link to="/">MiniInsurance</Link>
            <span>/</span>
            <Link to="/claims">Hồ sơ Bồi thường</Link>
            <span>/</span>
            <strong className="mono">{claim.code}</strong>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => nav('/claims')}>
              ← Quay lại danh sách
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav(`/policies/${claim.policyId}`)}>
              Xem HĐ {claim.policyCode} →
            </button>
          </div>
        </div>

        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span className="mono">{claim.code}</span>
              <span>— {claim.customerName}</span>
              <Badge text={claim.statusText} css={claim.statusCss} />
              {claim.approvalLevel === 2 && <Badge text="Thẩm quyền Cấp L2 (>30tr)" css="warning" />}
            </h1>
            <div className="ws-subtitle">
              <span>HĐ: <button type="button" className="code-link" onClick={() => nav(`/policies/${claim.policyId}`)}>{claim.policyCode}</button></span>
              <span>· Biển số: <b className="mono">{claim.vehiclePlate}</b></span>
              <span>· Hãng BH: <b>{claim.insurer}</b></span>
              <span>· STBH: <b className="tnum">{fmtMoney(claim.sumInsured)}</b></span>
              {claim.lienholderBank && <Badge text={`Thụ hưởng NH: ${claim.lienholderBank}`} css="warning" />}
            </div>
          </div>

          <div className="ws-actions">
            <button type="button" className="btn ghost sm" onClick={() => api.previewClaimGuarantee(claim.id, claim.code).catch(e => flash(false, e.message))}>
              <Icon name="printer" size={14} /><span>Thư Bảo lãnh (.pdf)</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => api.previewClaimAssessment(claim.id, claim.code).catch(e => flash(false, e.message))}>
              <Icon name="fileCheck" size={14} /><span>Biên bản Giám định (.pdf)</span>
            </button>
            {(claim.status === 0 || claim.status === 4 || claim.status === 5) && (
              <button type="button" className="btn danger sm" onClick={() => setRejectPanelOpen(v => !v)}>
                Từ chối BT
              </button>
            )}
            {claim.status !== 3 && (
              <button type="button" className="btn ghost sm" style={{ color: 'var(--err)', borderColor: 'var(--err-border)' }} onClick={() => setDeleteConfirmOpen(v => !v)}>
                Xóa HS
              </button>
            )}
          </div>
        </div>

        {claim.status !== 2 ? (
          <WorkflowStepper
            steps={CLAIM_STEPS}
            currentIdx={claimStepIdx(claim.status)}
            onSelectStep={(idx) => {
              const map = ['fnol', 'fnol', 'estimate', 'approval', 'payout']
              setActiveTab(map[idx] || 'fnol')
            }}
          />
        ) : (
          <div className="ws-inline-panel danger" style={{ padding: '10px 14px' }}>
            <strong>Hồ sơ bồi thường đã bị Từ chối</strong> — Lý do: {claim.assessmentNote || 'Không thuộc phạm vi bảo hiểm'} ({claim.assessedBy || '—'} · {fmtDate(claim.assessedAt)})
          </div>
        )}
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* INLINE REJECT PANEL */}
      {rejectPanelOpen && (
        <div className="ws-inline-panel danger">
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <strong style={{ color: 'var(--err)' }}>Xác nhận Từ chối Bồi thường — {claim.code}</strong>
            <button type="button" className="btn gray xs" onClick={() => setRejectPanelOpen(false)}>Đóng</button>
          </div>
          <div className="row">
            <input
              style={{ flex: 1, minWidth: 220 }}
              value={rejectReason}
              onChange={e => setRejectReason(e.target.value)}
              placeholder="Nhập căn cứ từ chối (VD: Ngoài phạm vi bảo hiểm / Thiếu hồ sơ CSGT)..."
            />
            <button
              type="button"
              className="btn danger sm"
              onClick={async () => {
                const r = await run(() => api.assessClaim(claim.id, { approve: false, assessedAmount: 0, note: rejectReason || 'Không thuộc phạm vi bảo hiểm', by: approver }))
                if (r) setRejectPanelOpen(false)
              }}
            >
              Xác nhận Từ chối BT
            </button>
          </div>
        </div>
      )}

      {/* INLINE DELETE PANEL */}
      {deleteConfirmOpen && (
        <div className="ws-inline-panel danger">
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <span>Bạn có chắc muốn xóa hồ sơ bồi thường <b className="mono">{claim.code}</b>? (Chỉ áp dụng cho hồ sơ chưa chi trả UNC).</span>
            <div className="row">
              <button type="button" className="btn gray xs" onClick={() => setDeleteConfirmOpen(false)}>Hủy</button>
              <button
                type="button"
                className="btn danger xs"
                onClick={async () => {
                  try {
                    const r = await api.deleteClaim(claim.id)
                    notify(true, r.data?.msg || `Đã xóa hồ sơ ${claim.code}.`)
                    nav('/claims')
                  } catch (e) {
                    setDeleteConfirmOpen(false)
                    flash(false, e.message)
                  }
                }}
              >
                Xác nhận Xóa
              </button>
            </div>
          </div>
        </div>
      )}

      {/* 4 KPI CARDS */}
      <div className="ws-kpi-4">
        <div className="ws-kpi-card">
          <span className="k-label">Số tiền yêu cầu (FNOL)</span>
          <span className="k-val">{fmtMoney(claim.claimAmount)}</span>
          <span className="k-sub">Ngày sự cố: {fmtDate(claim.incidentDate)} · {items.length} hạng mục</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Mức duyệt ròng (Net Approved)</span>
          <span className="k-val" style={{ color: 'var(--brand)' }}>{netVal != null ? fmtMoney(netVal) : 'Chưa chốt'}</span>
          <span className="k-sub">{needsL2 ? 'Cấp L2 (> 30tr)' : 'Cấp L1 (<= 30tr)'} · Lỗi BH {claim.faultRatioPct ?? 100}%</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Khấu hao / Miễn thường / Chế tài</span>
          <span className="k-val" style={{ color: 'var(--warn)' }}>{fmtMoney((claim.depreciationAmount || 0) + (claim.deductibleApplied || 0) + (claim.penaltyDeductionAmount || 0))}</span>
          <span className="k-sub">KH {claim.depreciationPct || 0}% · KT {fmtMoney(claim.deductibleApplied)} · CT {fmtMoney(claim.penaltyDeductionAmount)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Giải ngân &amp; Thế quyền</span>
          <span className="k-val" style={{ color: claim.status === 3 ? 'var(--ok)' : 'var(--text)' }}>
            {claim.status === 3 ? (claim.payoutRefNo || 'Đã UNC') : (claim.subrogationStatus && claim.subrogationStatus !== 'None' ? claim.subrogationStatus : claim.statusText)}
          </span>
          <span className="k-sub">
            {claim.paidAt ? `Chi trả ${fmtDate(claim.paidAt)}` : (claim.slaDueAt ? `Hạn SLA: ${fmtDate(claim.slaDueAt)}` : `Gara: ${claim.garageName || '—'}`)}
          </span>
        </div>
      </div>

      {/* 5 STRUCTURED TABS */}
      <div className="ws-tabs-bar" role="tablist" aria-label="Phân vùng chi tiết hồ sơ bồi thường">
        {CLAIM_TABS.map(tab => {
          const count =
            tab.key === 'fnol' ? allEvidencePhotos.length :
            tab.key === 'estimate' ? items.length :
            tab.key === 'subrogation' ? filteredAudits.length : null
          return (
            <button
              key={tab.key}
              type="button"
              role="tab"
              aria-selected={activeTab === tab.key}
              className={`ws-tab ${activeTab === tab.key ? 'active' : ''}`}
              onClick={() => setActiveTab(tab.key)}
            >
              <span>{tab.label}</span>
              {count !== null && <span className="ws-tab-count">{count}</span>}
            </button>
          )
        })}
      </div>

      {/* TAB 1: FNOL & GIÁM ĐỊNH HIỆN TRƯỜNG + EVIDENCE PHOTO GALLERY */}
      {activeTab === 'fnol' && (
        <div className="ws-page">
          <div className="ws-grid-2">
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Hồ sơ Sự cố Ban đầu (FNOL Metadata)</h3>
                {claim.status !== 3 && (
                  <button type="button" className="btn ghost xs" onClick={() => setEditingFnol(v => !v)}>
                    {editingFnol ? 'Đóng sửa' : 'Chỉnh sửa FNOL'}
                  </button>
                )}
              </div>
              {editingFnol ? (
                <div className="form-grid">
                  <div><label>Ngày sự cố</label><input type="date" value={fnolEdit.incidentDate} onChange={e => setFnolEdit(s => ({ ...s, incidentDate: e.target.value }))} /></div>
                  <div><label>Số tiền yêu cầu (₫)</label><input type="number" value={fnolEdit.claimAmount} onChange={e => setFnolEdit(s => ({ ...s, claimAmount: e.target.value }))} /></div>
                  <div style={{ gridColumn: '1 / -1' }}><label>Xưởng / Gara tiếp nhận</label><input value={fnolEdit.garageName} onChange={e => setFnolEdit(s => ({ ...s, garageName: e.target.value }))} /></div>
                  <div style={{ gridColumn: '1 / -1' }}><label>Mô tả diễn biến tổn thất</label><textarea rows={3} value={fnolEdit.description} onChange={e => setFnolEdit(s => ({ ...s, description: e.target.value }))} /></div>
                  <div style={{ gridColumn: '1 / -1' }} className="row">
                    <button
                      type="button"
                      className="btn sm"
                      onClick={async () => {
                        const r = await run(() => api.updateClaim(claim.id, {
                          incidentDate: fnolEdit.incidentDate,
                          description: fnolEdit.description,
                          claimAmount: Number(fnolEdit.claimAmount),
                          garageName: fnolEdit.garageName
                        }))
                        if (r) setEditingFnol(false)
                      }}
                    >
                      Lưu cập nhật FNOL
                    </button>
                    <button type="button" className="btn gray sm" onClick={() => setEditingFnol(false)}>Hủy</button>
                  </div>
                </div>
              ) : (
                <>
                  <div className="dl">
                    <div className="dl-item"><span className="k">Mã hồ sơ</span><span className="v mono">{claim.code}</span></div>
                    <div className="dl-item"><span className="k">Ngày xảy ra sự cố</span><span className="v">{fmtDate(claim.incidentDate)}</span></div>
                    <div className="dl-item"><span className="k">Ngày mở hồ sơ</span><span className="v">{fmtDate(claim.createdAt)}</span></div>
                    <div className="dl-item"><span className="k">Điểm rủi ro (RiskScore)</span><span className="v">{claim.riskScore ?? 0} / 100</span></div>
                  </div>
                  <div className="ws-inline-panel" style={{ padding: '10px 12px', background: '#f8fafc' }}>
                    <div className="muted" style={{ fontWeight: 700, textTransform: 'uppercase', fontSize: 10.5 }}>Mô tả tổn thất</div>
                    <div style={{ marginTop: 4 }}>{claim.description}</div>
                  </div>
                </>
              )}
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Bước 2: Giám định Hiện trường (Loss Survey)</h3>
                <Badge text={claim.photosChecked ? '✓ Đủ ảnh hiện trường' : 'Chưa xác nhận ảnh'} css={claim.photosChecked ? 'success' : 'warning'} />
              </div>
              <div className="form-grid">
                <div><label>Giám định viên phụ trách *</label><input value={surveyorName} onChange={e => setSurveyorName(e.target.value)} /></div>
                <div>
                  <label>Chọn Gara bảo lãnh</label>
                  <select value={garages.some(g => g.name === garageName) ? garageName : ''} onChange={e => setGarageName(e.target.value)}>
                    <option value="">-- Nhập tay / chọn Gara --</option>
                    {garages.map(g => <option key={g.id} value={g.name}>{g.garageCode} · {g.name}</option>)}
                  </select>
                </div>
                <div style={{ gridColumn: '1 / -1' }}><label>Gara sửa chữa thực tế</label><input value={garageName} onChange={e => setGarageName(e.target.value)} /></div>
                <div style={{ gridColumn: '1 / -1' }}><label>Biên bản / Ghi chú giám định hiện trường</label><textarea rows={2} value={surveyNote} onChange={e => setSurveyNote(e.target.value)} /></div>
              </div>
              <label className="row" style={{ marginTop: 10, cursor: 'pointer' }}>
                <input type="checkbox" checked={photosChecked} onChange={e => setPhotosChecked(e.target.checked)} />
                <span>Đã kiểm tra đủ ảnh 4 góc xe, biển số, số khung VIN &amp; đồng hồ Odo</span>
              </label>
              <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
                <span className="muted">Hoàn tất giám định: {fmtDate(claim.surveyCompletedAt)}</span>
                {(claim.status === 0 || claim.status === 4) && (
                  <button
                    type="button"
                    className="btn sm"
                    onClick={async () => {
                      const r = await run(() => api.surveyClaim(claim.id, { surveyorName, garageName, surveyNote, photosChecked }))
                      if (r) setActiveTab('estimate')
                    }}
                  >
                    Lưu Giám định &amp; Sang Báo giá Gara →
                  </button>
                )}
              </div>
            </div>
          </div>

          {/* EVIDENCE PHOTO GALLERY & UPLOADER (CLICK-TO-ZOOM) */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Thư viện Ảnh Hiện trường &amp; Bằng chứng Giám định ({allEvidencePhotos.length} ảnh)</h3>
              <span className="muted">Bấm vào bất kỳ ảnh nào để phóng to 100% / 150% / 200%</span>
            </div>
            <div className="evidence-grid" style={{ marginBottom: 14 }}>
              {allEvidencePhotos.map(ph => (
                <div key={ph.id} className="evidence-card">
                  <button
                    type="button"
                    className="evidence-thumb-btn"
                    onClick={() => setLightbox({ open: true, src: ph.src, title: `${claim.code} — ${ph.title}`, subtitle: ph.sub })}
                    title="Bấm để phóng to ảnh hiện trường"
                  >
                    <img src={ph.src} alt={ph.title} data-no-zoom="1" />
                  </button>
                  <div className="evidence-meta">
                    <div className="row" style={{ justifyContent: 'space-between', gap: 4 }}>
                      <span className="evidence-title">{ph.title}</span>
                      {ph.custom && (
                        <button type="button" className="btn ghost xs" onClick={() => removeCustomPhoto(ph.id)} title="Xóa ảnh">✕</button>
                      )}
                    </div>
                    <span className="evidence-sub">{ph.sub}</span>
                  </div>
                </div>
              ))}
            </div>

            <div className="ws-inline-panel" style={{ background: '#f8fafc', padding: '12px 14px' }}>
              <div className="form-grid" style={{ alignItems: 'end' }}>
                <div>
                  <label>Chú thích ảnh bổ sung</label>
                  <input value={uploadCaption} onChange={e => setUploadCaption(e.target.value)} placeholder="VD: Ảnh chụp cận cảnh vết móp cản trước..." />
                </div>
                <div>
                  <VinaImageUploader
                    label="Tải ảnh hiện trường mới (nén tự động)"
                    value={uploadDraft}
                    onChange={setUploadDraft}
                    aspect="16:9"
                    maxWidth={960}
                  />
                </div>
                <div style={{ alignSelf: 'flex-end' }}>
                  <button type="button" className="btn sm" disabled={!uploadDraft} onClick={addUploadedPhoto}>
                    + Thêm vào Thư viện ảnh
                  </button>
                </div>
              </div>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center', marginTop: 10 }}>
                <input
                  style={{ flex: 1, minWidth: 220 }}
                  value={uploadDraft}
                  onChange={e => setUploadDraft(e.target.value)}
                  placeholder="Hoặc dán URL Ảnh / Video MP4 / Biên bản PDF (ngăn cách ; hoặc xuống dòng)..."
                />
                <label className="btn ghost sm" style={{ margin: 0, cursor: 'pointer' }}>
                  + Chọn Video / PDF
                  <input
                    type="file"
                    accept="video/mp4,video/webm,.pdf,application/pdf,image/*"
                    style={{ display: 'none' }}
                    onChange={ev => {
                      const file = ev.target.files?.[0]; ev.target.value = ''; if (!file) return
                      const rd = new FileReader()
                      rd.onload = () => setUploadDraft(String(rd.result || ''))
                      rd.readAsDataURL(file)
                    }}
                  />
                </label>
              </div>
              {uploadDraft && splitMediaList(uploadDraft).some(s => isVideoMediaSrc(s) || isPdfMediaSrc(s)) && (
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 8 }}>
                  {splitMediaList(uploadDraft).map((src, idx) =>
                    isVideoMediaSrc(src) ? (
                      <video key={idx} src={src} controls preload="metadata" style={{ maxWidth: 280, maxHeight: 160, borderRadius: 8, background: '#0f172a' }} />
                    ) : isPdfMediaSrc(src) ? (
                      <a key={idx} href={src} target="_blank" rel="noreferrer" className="btn ghost xs">Biên bản PDF #{idx + 1} ↗</a>
                    ) : null
                  )}
                </div>
              )}
            </div>
          </div>
        </div>
      )}

      {/* TAB 2: BẢNG KÊ BÁO GIÁ GARA (ESTIMATE ITEMS) */}
      {activeTab === 'estimate' && (
        <div className="ws-grid-main-side">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
            <div className="card" style={{ padding: 0, marginBottom: 0 }}>
              <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
                <h3 className="card-title">Bảng kê Báo giá Sửa chữa Xưởng ({items.length} hạng mục)</h3>
                <button type="button" className="btn ghost sm" onClick={addLine}>+ Thêm dòng hạng mục</button>
              </div>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table data-no-row-detail="true">
                  <thead>
                    <tr>
                      <th style={{ width: 130 }}>Nhóm</th>
                      <th>Hạng mục / Phụ tùng</th>
                      <th style={{ width: 70 }}>SL</th>
                      <th style={{ width: 135 }}>Đề xuất (₫)</th>
                      <th style={{ width: 135 }}>Duyệt (₫)</th>
                      <th style={{ width: 85 }}>% KH dòng</th>
                      <th>Ghi chú</th>
                      <th style={{ width: 46 }}></th>
                    </tr>
                  </thead>
                  <tbody>
                    {items.map((it, idx) => (
                      <tr key={idx}>
                        <td>
                          <select value={it.itemType} onChange={e => updateLine(idx, 'itemType', e.target.value)}>
                            <option value="Phụ tùng">Phụ tùng</option>
                            <option value="Nhân công">Nhân công</option>
                            <option value="Vật tư sơn">Vật tư sơn</option>
                          </select>
                        </td>
                        <td><input value={it.partName} onChange={e => updateLine(idx, 'partName', e.target.value)} placeholder="Tên phụ tùng / công việc..." /></td>
                        <td><input type="number" min="1" value={it.quantity} onChange={e => updateLine(idx, 'quantity', Number(e.target.value || 1))} /></td>
                        <td><input type="number" value={it.proposedAmount} onChange={e => updateLine(idx, 'proposedAmount', Number(e.target.value || 0))} /></td>
                        <td><input type="number" value={it.approvedAmount} onChange={e => updateLine(idx, 'approvedAmount', Number(e.target.value || 0))} /></td>
                        <td><input type="number" min="0" max="80" value={it.depreciationPct || 0} onChange={e => updateLine(idx, 'depreciationPct', Number(e.target.value || 0))} /></td>
                        <td><input value={it.note || ''} onChange={e => updateLine(idx, 'note', e.target.value)} placeholder="Mã PT / ghi chú..." /></td>
                        <td><button type="button" className="btn ghost xs" onClick={() => removeLine(idx)}>✕</button></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Tham số Khấu hao, Tỷ lệ Lỗi &amp; Miễn thường</h3>
                <span className="muted">Áp dụng tự động lên toàn bảng kê</span>
              </div>
              <div className="form-grid">
                <div><label>Gara thực hiện sửa chữa</label><input value={garageName} onChange={e => setGarageName(e.target.value)} /></div>
                <div><label>% Khấu hao phụ tùng chung</label><input type="number" min="0" max="80" value={depPct} onChange={e => setDepPct(Number(e.target.value || 0))} /></div>
                <div><label>% Trách nhiệm BH (Lỗi %)</label><input type="number" min="1" max="100" value={faultPct} onChange={e => setFaultPct(Number(e.target.value || 100))} /></div>
                <div><label>Mức khấu trừ hợp đồng (₫)</label><input type="number" min="0" value={deductible} onChange={e => setDeductible(Number(e.target.value || 0))} /></div>
                <div style={{ gridColumn: '1 / -1' }}>
                  <label>Ghi chú báo giá Gara</label>
                  <input value={estNote} onChange={e => setEstNote(e.target.value)} placeholder="VD: Đã đối chiếu báo giá phụ tùng chính hãng MiniService..." />
                </div>
              </div>
            </div>
          </div>

          <aside className="card" style={{ marginBottom: 0, position: 'sticky', top: 72 }}>
            <div className="card-header">
              <h3 className="card-title">Tổng hợp Tính toán Bồi thường</h3>
              <Badge text={estimateSummary.netBeforeSanction > 30000000 ? 'Cấp L2 (>30tr)' : 'Cấp L1 (<=30tr)'} css={estimateSummary.netBeforeSanction > 30000000 ? 'warning' : 'success'} />
            </div>
            <div className="ws-breakdown">
              <div className="ws-breakdown-row"><span className="muted">Tổng Gara đề xuất</span><strong className="tnum">{fmtMoney(estimateSummary.proposedTotal)}</strong></div>
              <div className="ws-breakdown-row"><span className="muted">Tổng duyệt trước khấu hao</span><strong className="tnum">{fmtMoney(estimateSummary.approvedLines)}</strong></div>
              <div className="ws-breakdown-row"><span className="muted">(-) Khấu hao phụ tùng</span><strong className="tnum" style={{ color: 'var(--warn)' }}>-{fmtMoney(estimateSummary.partsDep)}</strong></div>
              <div className="ws-breakdown-row"><span className="muted">Sau khấu hao × Lỗi {faultPct}%</span><strong className="tnum">{fmtMoney(estimateSummary.afterFault)}</strong></div>
              <div className="ws-breakdown-row"><span className="muted">(-) Miễn thường hợp đồng</span><strong className="tnum" style={{ color: 'var(--warn)' }}>-{fmtMoney(deductible)}</strong></div>
              {Number(penaltyAmt) > 0 && (
                <div className="ws-breakdown-row"><span className="muted">(-) Chế tài giảm trừ hiện có</span><strong className="tnum" style={{ color: 'var(--err)' }}>-{fmtMoney(penaltyAmt)}</strong></div>
              )}
              <div className="ws-breakdown-row total">
                <span>Duyệt ròng dự kiến</span>
                <span className="tnum">{fmtMoney(estimateSummary.netBeforeSanction)}</span>
              </div>
            </div>

            <div style={{ marginTop: 14, display: 'flex', flexDirection: 'column', gap: 8 }}>
              {(claim.status === 4 || claim.status === 5) ? (
                <button
                  type="button"
                  className="btn"
                  style={{ width: '100%' }}
                  onClick={async () => {
                    const r = await run(() => api.estimateClaim(claim.id, {
                      garageName,
                      items,
                      depreciationPct: Number(depPct),
                      faultRatioPct: Number(faultPct),
                      deductibleApplied: Number(deductible),
                      note: estNote
                    }))
                    if (r) setActiveTab('approval')
                  }}
                >
                  Chốt Báo giá &amp; Chuyển Duyệt L1/L2 →
                </button>
              ) : (
                <div className="muted">
                  {claim.status === 0
                    ? 'Cần hoàn tất Bước 2 (Giám định hiện trường) trước khi chốt báo giá Gara.'
                    : 'Báo giá Gara đã được chốt ở giai đoạn trước.'}
                </div>
              )}
            </div>
          </aside>
        </div>
      )}

      {/* TAB 3: PHÊ DUYỆT L1/L2 & GIẢI CHẤP NGÂN HÀNG (LIENHOLDER) */}
      {activeTab === 'approval' && (
        <div className="ws-grid-2">
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Bước 4: Phê duyệt Phương án Bồi thường (L1 / L2)</h3>
              <Badge text={needsL2 ? 'Bắt buộc Cấp 2 (> 30tr)' : 'Thẩm quyền Cấp 1 (<= 30tr)'} css={needsL2 ? 'warning' : 'success'} />
            </div>
            <div className="dl">
              <div className="dl-item"><span className="k">Trạng thái duyệt</span><span className="v">{claim.statusText}</span></div>
              <div className="dl-item"><span className="k">Cấp thẩm quyền</span><span className="v">Cấp {claim.approvalLevel || (needsL2 ? 2 : 1)}</span></div>
              <div className="dl-item"><span className="k">Duyệt Cấp 1 (L1)</span><span className="v">{claim.approvedByL1 ? `${claim.approvedByL1} (${fmtDate(claim.approvedAtL1)})` : 'Chưa duyệt'}</span></div>
              <div className="dl-item"><span className="k">Duyệt Cấp 2 (L2)</span><span className="v">{claim.approvedByL2 ? `${claim.approvedByL2} (${fmtDate(claim.approvedAtL2)})` : (needsL2 ? 'Bắt buộc ký L2' : 'Không yêu cầu')}</span></div>
            </div>

            {claim.status === 5 ? (
              <div className="ws-inline-panel ok" style={{ marginTop: 10 }}>
                <div className="form-grid">
                  <div><label>Số tiền phê duyệt cuối (₫) *</label><input type="number" value={approveAmt} onChange={e => setApproveAmt(e.target.value)} /></div>
                  <div><label>Người phê duyệt *</label><input value={approver} onChange={e => setApprover(e.target.value)} /></div>
                  <div style={{ gridColumn: '1 / -1' }}><label>Kết luận phê duyệt / Bảo lãnh</label><input value={approveNote} onChange={e => setApproveNote(e.target.value)} placeholder="Đủ điều kiện cấp Thư bảo lãnh sửa chữa..." /></div>
                </div>
                {needsL2 && (
                  <label className="row" style={{ marginTop: 10, color: 'var(--warn)', fontWeight: 700, cursor: 'pointer' }}>
                    <input type="checkbox" checked={approveL2} onChange={e => setApproveL2(e.target.checked)} />
                    <span>Xác nhận Phê duyệt Cấp 2 (Trưởng phòng Bồi thường / Đại diện Hãng BH) cho hồ sơ &gt; 30.000.000 ₫</span>
                  </label>
                )}
                <div className="row" style={{ marginTop: 12 }}>
                  <button
                    type="button"
                    className="btn success sm"
                    onClick={async () => {
                      const r = await run(() => api.assessClaim(claim.id, {
                        approve: true,
                        assessedAmount: Number(approveAmt),
                        note: approveNote || 'Đã duyệt phương án bồi thường',
                        by: approver,
                        approveL2
                      }))
                      if (r) setActiveTab('payout')
                    }}
                  >
                    ✓ Phê duyệt &amp; Chuyển Giải ngân →
                  </button>
                  <button
                    type="button"
                    className="btn danger sm"
                    onClick={() => run(() => api.assessClaim(claim.id, { approve: false, assessedAmount: 0, note: approveNote || 'Không thuộc phạm vi bảo hiểm', by: approver }))}
                  >
                    ✕ Từ chối Bồi thường
                  </button>
                </div>
              </div>
            ) : (
              <div className="ws-inline-panel" style={{ marginTop: 10, background: '#f8fafc' }}>
                <div className="muted">
                  {claim.status === 1 || claim.status === 3
                    ? `Đã duyệt phương án bồi thường số tiền ${fmtMoney(netVal)} bởi ${claim.assessedBy || '—'} ngày ${fmtDate(claim.assessedAt)}. Ghi chú: ${claim.assessmentNote || '—'}`
                    : 'Vui lòng hoàn tất Báo giá Gara (Tab 2) để mở cổng phê duyệt L1/L2.'}
                </div>
              </div>
            )}
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Kiểm soát Giải chấp Ngân hàng Thụ hưởng (Lienholder)</h3>
              <Badge text={claim.lienholderBank ? claim.lienholderBank : 'Không vay NH'} css={claim.lienholderBank ? 'warning' : 'success'} />
            </div>
            {claim.lienholderBank ? (
              <>
                <div className="ws-inline-panel warn" style={{ marginBottom: 12 }}>
                  <strong>Khóa Bảo vệ Quyền lợi Ngân hàng ({claim.lienholderBank}):</strong>
                  <div className="muted" style={{ marginTop: 4 }}>
                    • Chi trả trực tiếp cho <b>Gara sửa chữa (Bảo lãnh)</b> hoặc <b>Ngân hàng thụ hưởng</b>: Được phép giải ngân ngay sau khi duyệt.<br />
                    • Chi trả trực tiếp cho <b>Chủ xe / Khách hàng</b>: BẮT BUỘC phải có <b>Công văn giải chấp / Ủy quyền nhận tiền</b> của {claim.lienholderBank}.
                  </div>
                </div>
                {matchedBank && (
                  <div className="dl">
                    <div className="dl-item"><span className="k">Chi nhánh / Đầu mối</span><span className="v">{matchedBank.branchName || '—'} · {matchedBank.lienContactName || '—'}</span></div>
                    <div className="dl-item"><span className="k">Hotline / Email</span><span className="v">{matchedBank.hotline || '—'} · {matchedBank.lienContactEmail || '—'}</span></div>
                    <div className="dl-item"><span className="k">Ngưỡng bắt buộc giải chấp</span><span className="v tnum">{fmtMoney(matchedBank.requireReleaseOverAmount)}</span></div>
                    <div className="dl-item"><span className="k">Điều khoản thụ hưởng</span><span className="v">{matchedBank.standardLienClause || '—'}</span></div>
                  </div>
                )}
                <div className="form-grid" style={{ marginTop: 8 }}>
                  <div>
                    <label>Số công văn giải chấp Ngân hàng</label>
                    <input value={lienReleaseRef} onChange={e => setLienReleaseRef(e.target.value)} placeholder="VD: CV-GC-2026-088" />
                  </div>
                  <div style={{ alignSelf: 'flex-end' }}>
                    <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                      <input type="checkbox" checked={lienReleased} onChange={e => setLienReleased(e.target.checked)} />
                      <span>Đã xác thực Văn bản giải chấp {claim.lienholderBank}</span>
                    </label>
                  </div>
                </div>
              </>
            ) : (
              <div className="ws-inline-panel ok">
                <strong>Hợp đồng không có Ngân hàng thụ hưởng (Lienholder).</strong>
                <div className="muted" style={{ marginTop: 4 }}>
                  Hồ sơ không bị ràng buộc khóa giải chấp — có thể giải ngân trực tiếp cho Gara bảo lãnh hoặc Chủ xe sau khi duyệt L1/L2.
                </div>
              </div>
            )}
          </div>
        </div>
      )}

      {/* TAB 4: GIẢI NGÂN & HÓA ĐƠN GARA VAT */}
      {activeTab === 'payout' && (
        <div className="ws-grid-2">
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Bước 5: Ủy nhiệm chi &amp; Giải ngân Bồi thường (Payout)</h3>
              <Badge text={claim.status === 3 ? 'Đã chi trả UNC' : claim.status === 1 ? 'Sẵn sàng giải ngân' : 'Chờ duyệt'} css={claim.status === 3 ? 'success' : claim.status === 1 ? 'primary' : 'secondary'} />
            </div>

            {claim.status === 3 ? (
              <div className="ws-inline-panel ok">
                <div style={{ fontWeight: 700, fontSize: 14, marginBottom: 8 }}>✓ Hồ sơ đã hoàn tất Giải ngân Bồi thường</div>
                <div className="dl" style={{ marginBottom: 0 }}>
                  <div className="dl-item"><span className="k">Số chứng từ UNC</span><span className="v mono">{claim.payoutRefNo || '—'}</span></div>
                  <div className="dl-item"><span className="k">Ngày chi trả</span><span className="v">{fmtDate(claim.paidAt)}</span></div>
                  <div className="dl-item"><span className="k">Đối tượng nhận</span><span className="v">{claim.payeeType || 'Garage'}</span></div>
                  <div className="dl-item"><span className="k">Đơn vị thụ hưởng</span><span className="v">{claim.payeeName || '—'}</span></div>
                  <div className="dl-item"><span className="k">Số tiền giải ngân</span><span className="v tnum" style={{ color: 'var(--ok)' }}><b>{fmtMoney(netVal)}</b></span></div>
                  {claim.lienholderReleaseRef && (
                    <div className="dl-item"><span className="k">Công văn giải chấp NH</span><span className="v mono">{claim.lienholderReleaseRef}</span></div>
                  )}
                </div>
              </div>
            ) : claim.status === 1 ? (
              <>
                {claim.lienholderBank && (
                  <div className={`ws-inline-panel ${hasBankLock ? 'danger' : 'warn'}`} style={{ marginBottom: 12 }}>
                    <strong>{hasBankLock ? '🔒 Đang khóa chi trả cho Chủ xe:' : 'Lưu ý Ngân hàng thụ hưởng:'}</strong> Hợp đồng thụ hưởng <b>{claim.lienholderBank}</b>. Chi trả cho Gara/Ngân hàng hoặc tick xác nhận Công văn giải chấp nếu trả Chủ xe.
                  </div>
                )}
                <div className="form-grid">
                  <div>
                    <label>Đối tượng nhận tiền *</label>
                    <select value={payeeType} onChange={e => setPayeeType(e.target.value)}>
                      <option value="Garage">Xưởng / Gara sửa chữa (Bảo lãnh)</option>
                      <option value="Customer">Chủ xe / Khách hàng</option>
                      <option value="Bank">Ngân hàng thụ hưởng</option>
                    </select>
                  </div>
                  <div><label>Tên đơn vị / người thụ hưởng *</label><input value={payeeName} onChange={e => setPayeeName(e.target.value)} placeholder={claim.garageName || claim.customerName} /></div>
                  <div><label>Số chứng từ chuyển khoản (UNC) *</label><input value={refNo} onChange={e => setRefNo(e.target.value)} placeholder="VD: UNC-PVI-2612-001" /></div>
                  {claim.lienholderBank && (
                    <div><label>Số công văn giải chấp Bank</label><input value={lienReleaseRef} onChange={e => setLienReleaseRef(e.target.value)} placeholder="VD: CV-GC-2026..." /></div>
                  )}
                </div>
                {claim.lienholderBank && payeeType === 'Customer' && (
                  <label className="row" style={{ marginTop: 10, cursor: 'pointer' }}>
                    <input type="checkbox" checked={lienReleased} onChange={e => setLienReleased(e.target.checked)} />
                    <span>Đã đối chiếu &amp; lưu Văn bản giải chấp của {claim.lienholderBank}</span>
                  </label>
                )}
                <div style={{ marginTop: 12 }}>
                  <button
                    type="button"
                    className="btn success sm"
                    disabled={hasBankLock}
                    onClick={() => run(() => api.payoutClaim(claim.id, {
                      refNo,
                      payeeType,
                      payeeName,
                      lienholderReleased: lienReleased,
                      lienholderReleaseRef: lienReleaseRef
                    }))}
                  >
                    ✓ Xác nhận Chi trả Bồi thường (UNC)
                  </button>
                </div>
              </>
            ) : (
              <div className="muted">Cần hoàn tất Phê duyệt L1/L2 (Tab 3) trước khi thực hiện giải ngân UNC.</div>
            )}
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Hóa đơn GTGT Gara (VAT) &amp; Chế tài Giảm trừ</h3>
              <span className="muted">Chứng từ hoàn thiện hồ sơ quyết toán</span>
            </div>
            <div className="form-grid">
              <div><label>Số Hóa đơn GTGT Gara</label><input value={repairInvoiceNo} onChange={e => setRepairInvoiceNo(e.target.value)} placeholder="HDGT-2026-00188" /></div>
              <div><label>Chế tài giảm trừ (₫)</label><input type="number" min="0" value={penaltyAmt} onChange={e => setPenaltyAmt(Number(e.target.value || 0))} /></div>
            </div>
            <div className="row" style={{ marginTop: 12 }}>
              <button
                type="button"
                className="btn sm"
                onClick={() => run(() => api.subrogationClaim(claim.id, {
                  subrogationStatus: subStatus,
                  subrogationExpected: Number(subExpected),
                  subrogationRecovered: Number(subRecovered),
                  penaltyDeductionAmount: Number(penaltyAmt),
                  repairInvoiceNo,
                  subrogationNote: subNote
                }), 'Đã lưu số Hóa đơn GTGT Gara & chế tài giảm trừ.')}
              >
                Lưu Hóa đơn Gara &amp; Chế tài
              </button>
              <button type="button" className="btn ghost sm" onClick={() => api.previewClaimGuarantee(claim.id, claim.code).catch(e => flash(false, e.message))}>
                In Thư Bảo lãnh (.pdf)
              </button>
              <button type="button" className="btn ghost sm" onClick={() => api.previewClaimAssessment(claim.id, claim.code).catch(e => flash(false, e.message))}>
                In Biên bản Giám định (.pdf)
              </button>
            </div>
          </div>
        </div>
      )}

      {/* TAB 5: THẾ QUYỀN (SUBROGATION) & NHẬT KÝ AUDIT */}
      {activeTab === 'subrogation' && (
        <div className="ws-page">
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Quản lý Thế quyền Đòi Bên thứ 3 (Subrogation Recovery)</h3>
              <Badge
                text={subStatus === 'SubrogationRecovered' ? 'Đã thu hồi thế quyền' : subStatus === 'SubrogationPending' ? 'Đang đòi bên thứ 3' : 'Không phát sinh'}
                css={subStatus === 'SubrogationRecovered' ? 'success' : subStatus === 'SubrogationPending' ? 'warning' : 'secondary'}
              />
            </div>
            <div className="form-grid">
              <div>
                <label>Trạng thái thế quyền</label>
                <select value={subStatus} onChange={e => setSubStatus(e.target.value)}>
                  <option value="None">Không phát sinh thế quyền</option>
                  <option value="SubrogationPending">Đang đòi bên thứ 3 (Subrogation Pending)</option>
                  <option value="SubrogationRecovered">Đã thu hồi thế quyền (Recovered)</option>
                </select>
              </div>
              <div><label>Số tiền dự kiến đòi bên thứ 3 (₫)</label><input type="number" min="0" value={subExpected} onChange={e => setSubExpected(Number(e.target.value || 0))} /></div>
              <div><label>Số tiền đã thu hồi thực tế (₫)</label><input type="number" min="0" value={subRecovered} onChange={e => setSubRecovered(Number(e.target.value || 0))} /></div>
              <div>
                <label>Tỷ lệ thu hồi thế quyền</label>
                <div className="ws-inline-panel" style={{ padding: '7px 11px', fontWeight: 700, color: 'var(--brand)' }}>{recoveryPct}%</div>
              </div>
              <div style={{ gridColumn: '1 / -1' }}>
                <label>Hồ sơ &amp; Ghi chú thế quyền (Biên bản CSGT / Hãng đối tác)</label>
                <textarea rows={2} value={subNote} onChange={e => setSubNote(e.target.value)} placeholder="VD: Biên bản CSGT xác định lỗi 100% thuộc xe 29C-555.12 (BH MIC)..." />
              </div>
            </div>
            <div style={{ marginTop: 12 }}>
              <button
                type="button"
                className="btn sm"
                onClick={() => run(() => api.subrogationClaim(claim.id, {
                  subrogationStatus: subStatus,
                  subrogationExpected: Number(subExpected),
                  subrogationRecovered: Number(subRecovered),
                  penaltyDeductionAmount: Number(penaltyAmt),
                  repairInvoiceNo,
                  subrogationNote: subNote
                }))}
              >
                Cập nhật Hồ sơ Thế quyền
              </button>
            </div>
          </div>

          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">Nhật ký Kiểm toán Hồ sơ Bồi thường (Audit Log)</h3>
              <label className="row" style={{ margin: 0, cursor: 'pointer', fontSize: 12 }}>
                <input type="checkbox" checked={showAllOrgAudit} onChange={e => setShowAllOrgAudit(e.target.checked)} />
                <span>Hiển thị 30 nhật ký gần nhất toàn tổ chức</span>
              </label>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Thời gian</th>
                    <th>Đối tượng</th>
                    <th>Hành động</th>
                    <th>Người thực hiện</th>
                    <th>Nội dung</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredAudits.map(a => (
                    <tr key={a.id}>
                      <td className="mono">{fmtDate(a.createdAt)}</td>
                      <td className="mono">{a.entityName} #{a.entityId}</td>
                      <td><Badge text={a.action} css="info" /></td>
                      <td><b>{a.actorName}</b> <span className="muted">({a.actorRole})</span></td>
                      <td>{a.summary}</td>
                    </tr>
                  ))}
                  {filteredAudits.length === 0 && (
                    <tr><td colSpan={5} className="muted">Chưa có nhật ký kiểm toán riêng cho hồ sơ {claim.code}. Bật hộp kiểm phía trên để xem nhật ký toàn tổ chức.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}

      {/* CLICK-TO-ZOOM EVIDENCE LIGHTBOX */}
      <VinaImageLightbox
        open={lightbox.open}
        src={lightbox.src}
        title={lightbox.title}
        subtitle={lightbox.subtitle}
        fileName={`${claim.code}-evidence.png`}
        onClose={() => setLightbox({ open: false, src: '', title: '', subtitle: '' })}
      />
    </div>
  )
}
