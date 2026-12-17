import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtDateInput, fmtMoney, TYPES } from '../api'
import { Icon, WorkflowStepper } from '../components/EnterprisePrimitives'
import { Badge, Flash } from '../components/UiShared'
import { openVinaMediaZoom, useVinaPageExport } from '../vinacore-ui/index.js'

const POLICY_TABS = [
  { key: 'info', label: '1. Thông tin HĐ, Xe VIN & ĐKBS (Riders)' },
  { key: 'uw', label: '2. Thẩm định (UW) & Giấy chứng nhận QR' },
  { key: 'receipts', label: '3. Thu phí, Biên nhận & XML TT78' },
  { key: 'endorsements', label: '4. SĐBS (Endorsements) & Tái tục' },
  { key: 'claims', label: '5. Hồ sơ Bồi thường (Claims)' },
  { key: 'commission', label: '6. Hoa hồng TT67 & Nhật ký Audit' }
]

const ENDORSEMENT_TYPES = [
  { value: 'PlateNumberUpdate', label: 'Cập nhật Biển số xe chính thức' },
  { value: 'OwnershipTransfer', label: 'Sang tên / Đổi Chủ xe' },
  { value: 'SumInsuredOrRiderChange', label: 'Điều chỉnh STBH / ĐKBS (+/- pro-rata)' },
  { value: 'LienholderUpdate', label: 'Cập nhật Ngân hàng Thụ hưởng (Lienholder)' }
]

function buildQrMatrix(text) {
  const size = 21
  const grid = Array.from({ length: size }, () => Array(size).fill(false))
  const reserved = Array.from({ length: size }, () => Array(size).fill(false))

  const placeFinder = (r0, c0) => {
    for (let r = -1; r <= 7; r++) {
      for (let c = -1; c <= 7; c++) {
        const rr = r0 + r
        const cc = c0 + c
        if (rr < 0 || cc < 0 || rr >= size || cc >= size) continue
        reserved[rr][cc] = true
        if (r === -1 || r === 7 || c === -1 || c === 7) {
          grid[rr][cc] = false
        } else {
          const border = r === 0 || r === 6 || c === 0 || c === 6
          const inner = r >= 2 && r <= 4 && c >= 2 && c <= 4
          grid[rr][cc] = border || inner
        }
      }
    }
  }

  placeFinder(0, 0)
  placeFinder(0, size - 7)
  placeFinder(size - 7, 0)

  for (let i = 8; i < size - 8; i++) {
    reserved[6][i] = true
    grid[6][i] = i % 2 === 0
    reserved[i][6] = true
    grid[i][6] = i % 2 === 0
  }

  let seed = 2166136261
  const str = String(text || 'MINIINSURANCE-CERT')
  for (let i = 0; i < str.length; i++) {
    seed ^= str.charCodeAt(i)
    seed = Math.imul(seed, 16777619)
  }

  for (let r = 0; r < size; r++) {
    for (let c = 0; c < size; c++) {
      if (reserved[r][c]) continue
      seed ^= (r * 31 + c * 17 + 7)
      seed = Math.imul(seed, 16777619)
      grid[r][c] = ((seed >>> 24) & 1) === 1
    }
  }
  return grid
}

function makeQrSvgMarkup(value, sizePx = 196) {
  const matrix = buildQrMatrix(value)
  const cells = matrix.length
  const quiet = 2
  const total = cells + quiet * 2
  let rects = `<rect width="${total}" height="${total}" fill="#ffffff"/>`
  for (let r = 0; r < cells; r++) {
    for (let c = 0; c < cells; c++) {
      if (matrix[r][c]) {
        rects += `<rect x="${c + quiet}" y="${r + quiet}" width="1" height="1" fill="#0f172a"/>`
      }
    }
  }
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${sizePx}" height="${sizePx}" viewBox="0 0 ${total} ${total}" shape-rendering="crispEdges">${rects}</svg>`
}

function PolicyQrCard({ policy, onVerify, verifyRes, verifying }) {
  const qrValue = `${window.location.origin}/api/public/verify-cert?code=${encodeURIComponent(policy.code)}&token=${encodeURIComponent(policy.certificateQrToken || '')}`
  const svgMarkup = useMemo(() => makeQrSvgMarkup(qrValue, 220), [qrValue])
  const svgDataUrl = useMemo(() => `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svgMarkup)}`, [svgMarkup])

  const openZoom = () => {
    openVinaMediaZoom({
      src: svgDataUrl,
      title: `Giấy chứng nhận điện tử QR — ${policy.code}`,
      subtitle: `Biển số ${policy.vehiclePlate} · Mã xác thực ${policy.certificateQrToken || 'N/A'}`,
      kind: 'qr',
      downloadName: `QR_GCN_${policy.code}.svg`
    })
  }

  return (
    <div className="qr-card">
      <div className="row" style={{ justifyContent: 'center' }}>
        <Badge text="GCN Điện tử NĐ 67/2023" css="primary" />
        <Badge text={policy.status === 1 ? 'Đang hiệu lực' : policy.statusText} css={policy.statusCss} />
      </div>
      <div
        className="qr-svg-box"
        role="button"
        tabIndex={0}
        onClick={openZoom}
        onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); openZoom() } }}
        title="Bấm để phóng to mã QR"
        data-custom-zoom="1"
      >
        <img
          src={svgDataUrl}
          alt={`QR Giấy chứng nhận ${policy.code}`}
          data-no-zoom="1"
          style={{ width: 176, height: 176, display: 'block', imageRendering: 'pixelated' }}
        />
      </div>
      <div className="mono" style={{ fontSize: 12, color: 'var(--brand)', fontWeight: 700 }}>
        Token: {policy.certificateQrToken || 'Chưa sinh mã'}
      </div>
      <div className="muted" style={{ maxWidth: 320, wordBreak: 'break-all' }}>
        {qrValue}
      </div>
      <div className="row" style={{ justifyContent: 'center', marginTop: 4 }}>
        <button type="button" className="btn ghost sm" onClick={openZoom}>
          Phóng to QR
        </button>
        <button type="button" className="btn sm" disabled={verifying} onClick={onVerify}>
          {verifying ? 'Đang kiểm định...' : 'Kiểm định QR trực tiếp'}
        </button>
      </div>
      {verifyRes && (
        <div className={`ws-inline-panel ${verifyRes.valid ? 'ok' : 'danger'}`} style={{ width: '100%', textAlign: 'left', marginTop: 6 }}>
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
            <strong>{verifyRes.valid ? '✓ Chứng nhận hợp lệ & đang hiệu lực' : '✕ Chứng nhận chưa hiệu lực / lỗi xác thực'}</strong>
            <Badge text={verifyRes.status || 'N/A'} css={verifyRes.valid ? 'success' : 'danger'} />
          </div>
          {verifyRes.error ? (
            <div className="muted" style={{ color: 'var(--err)' }}>{verifyRes.error}</div>
          ) : (
            <div className="muted">
              Chủ xe: <b>{verifyRes.customerName}</b> · Biển số: <b className="mono">{verifyRes.vehiclePlate}</b> · Hiệu lực: {verifyRes.startDate} → {verifyRes.endDate}
              {verifyRes.nd67Limits && <div>Hạn mức NĐ 67: <b>{verifyRes.nd67Limits}</b></div>}
            </div>
          )}
        </div>
      )}
    </div>
  )
}

function CreatePolicyWorkspace({ notify }) {
  const nav = useNavigate()
  const [insurers, setInsurers] = useState([])
  const [customers, setCustomers] = useState([])
  const [vehicles, setVehicles] = useState([])
  const [tariffs, setTariffs] = useState([])
  const [riders, setRiders] = useState([])
  const [banks, setBanks] = useState([])
  const [agents, setAgents] = useState([])
  const [selectedVehicle, setSelectedVehicle] = useState(null)
  const [selectedTariffId, setSelectedTariffId] = useState('')
  const [calcInfo, setCalcInfo] = useState(null)
  const [busy, setBusy] = useState(false)
  const [err, setErr] = useState('')

  const todayStr = new Date().toISOString().slice(0, 10)
  const nextYearStr = new Date(new Date().setFullYear(new Date().getFullYear() + 1)).toISOString().slice(0, 10)

  const [f, setF] = useState({
    customerId: '',
    vehicleId: '',
    agentId: '',
    customerName: '',
    customerPhone: '',
    vehiclePlate: '',
    vehicleModel: 'Hyundai Accent 1.5 AT',
    vehicleYear: new Date().getFullYear(),
    insurerId: '',
    type: 1,
    sumInsured: 560000000,
    premium: 7560000,
    startDate: todayStr,
    endDate: nextYearStr,
    seatCount: 5,
    isCommercialUse: false,
    deductibleAmount: 500000,
    ncbLevel: 0,
    includesFloodClause: false,
    includesTheftClause: false,
    includesGenuineGarage: false,
    lienholderBank: '',
    productCategory: 'Motor',
    autoUw: false,
    note: ''
  })

  useVinaPageExport({
    screenKey: 'ins-policy-new',
    title: 'Cấp Hợp đồng Bảo hiểm mới (NĐ 67/2023)',
    onExportExcel: () => api.exportWorkbook(),
    onExportPdf: () => api.exportSummaryPdf()
  })

  const runCalc = useCallback((next) => {
    const start = new Date(next.startDate || todayStr)
    const end = new Date(next.endDate || nextYearStr)
    const termMonths = Math.max(1, Math.round((end - start) / (1000 * 60 * 60 * 24 * 30)) || 12)
    api.calcPremium({
      type: Number(next.type),
      sumInsured: Number(next.sumInsured || 0),
      vehicleYear: Number(next.vehicleYear || new Date().getFullYear()),
      termMonths,
      seatCount: Number(next.seatCount || 5),
      isCommercial: Boolean(next.isCommercialUse),
      deductible: Number(next.deductibleAmount || 500000),
      ncbLevel: Number(next.ncbLevel || 0),
      flood: Boolean(next.includesFloodClause),
      theft: Boolean(next.includesTheftClause),
      genuineGarage: Boolean(next.includesGenuineGarage)
    }).then(r => {
      setCalcInfo(r.data)
      setF(s => ({
        ...s,
        premium: r.data.premium,
        sumInsured: Number(next.type) === 0 ? r.data.sumInsured : s.sumInsured
      }))
    }).catch(() => {})
  }, [todayStr, nextYearStr])

  useEffect(() => {
    Promise.allSettled([
      api.insurers({ isActive: true }),
      api.masterList('customers', { page: 1, pageSize: 100 }),
      api.masterList('vehicles', { page: 1, pageSize: 100 }),
      api.masterList('tariffs', { page: 1, pageSize: 100 }),
      api.masterList('riders', { page: 1, pageSize: 50 }),
      api.masterList('banks', { page: 1, pageSize: 50 }),
      api.masterList('agents', { page: 1, pageSize: 50 })
    ]).then(([insR, custR, vehR, tarR, ridR, bankR, agR]) => {
      if (insR.status === 'fulfilled') {
        const list = Array.isArray(insR.value.data) ? insR.value.data : insR.value.data.items || []
        setInsurers(list)
        if (list[0]) setF(s => ({ ...s, insurerId: s.insurerId || list[0].id }))
      }
      if (custR.status === 'fulfilled') setCustomers(custR.value.data?.items || [])
      if (vehR.status === 'fulfilled') setVehicles(vehR.value.data?.items || [])
      if (tarR.status === 'fulfilled') setTariffs(tarR.value.data?.items || [])
      if (ridR.status === 'fulfilled') setRiders(ridR.value.data?.items || [])
      if (bankR.status === 'fulfilled') setBanks(bankR.value.data?.items || [])
      if (agR.status === 'fulfilled') setAgents(agR.value.data?.items || [])
    })
    runCalc(f)
  }, [])

  const up = (k, v) => {
    const next = { ...f, [k]: v }
    setF(next)
    if (['type', 'sumInsured', 'vehicleYear', 'seatCount', 'isCommercialUse', 'deductibleAmount', 'ncbLevel', 'includesFloodClause', 'includesTheftClause', 'includesGenuineGarage', 'startDate', 'endDate'].includes(k)) {
      runCalc(next)
    }
  }

  const pickCustomer = (cid) => {
    const c = customers.find(x => String(x.id) === String(cid))
    if (!c) {
      setF(s => ({ ...s, customerId: '' }))
      return
    }
    setF(s => ({
      ...s,
      customerId: c.id,
      customerName: c.fullName || s.customerName,
      customerPhone: c.phone || s.customerPhone
    }))
  }

  const pickVehicle = (vid) => {
    const v = vehicles.find(x => String(x.id) === String(vid))
    setSelectedVehicle(v || null)
    if (!v) {
      setF(s => ({ ...s, vehicleId: '' }))
      return
    }
    const isComm = v.usageType && v.usageType !== 'NonCommercial'
    const next = {
      ...f,
      vehicleId: v.id,
      vehiclePlate: v.plateNumber || f.vehiclePlate,
      vehicleModel: [v.brand, v.model].filter(Boolean).join(' ') || f.vehicleModel,
      vehicleYear: v.manufactureYear || f.vehicleYear,
      seatCount: v.seatCount || f.seatCount,
      isCommercialUse: Boolean(isComm),
      sumInsured: v.estimatedMarketValue > 0 ? v.estimatedMarketValue : f.sumInsured,
      ncbLevel: v.currentNcbLevel ?? f.ncbLevel
    }
    setF(next)
    runCalc(next)
  }

  const pickTariff = (tid) => {
    setSelectedTariffId(tid)
    const t = tariffs.find(x => String(x.id) === String(tid))
    if (!t) return
    const next = {
      ...f,
      insurerId: t.insurerId || f.insurerId,
      type: t.insuranceType ?? f.type,
      isCommercialUse: t.usageType && t.usageType !== 'NonCommercial'
    }
    setF(next)
    runCalc(next)
  }

  const save = async (e) => {
    e?.preventDefault()
    setErr('')
    if (!f.customerName.trim() || !f.vehiclePlate.trim()) {
      setErr('Vui lòng nhập đầy đủ Tên khách hàng và Biển số xe.')
      return
    }
    if (!f.insurerId) {
      setErr('Vui lòng chọn Công ty Bảo hiểm.')
      return
    }
    setBusy(true)
    try {
      const payload = {
        customerId: f.customerId ? Number(f.customerId) : null,
        vehicleId: f.vehicleId ? Number(f.vehicleId) : null,
        agentId: f.agentId ? Number(f.agentId) : null,
        customerName: f.customerName.trim(),
        customerPhone: f.customerPhone?.trim() || null,
        vehiclePlate: f.vehiclePlate.trim(),
        vehicleModel: f.vehicleModel?.trim() || null,
        vehicleYear: Number(f.vehicleYear),
        insurerId: Number(f.insurerId),
        type: Number(f.type),
        sumInsured: Number(f.sumInsured),
        premium: Number(f.premium),
        startDate: f.startDate,
        endDate: f.endDate,
        seatCount: Number(f.seatCount),
        isCommercialUse: Boolean(f.isCommercialUse),
        deductibleAmount: Number(f.deductibleAmount),
        ncbLevel: Number(f.ncbLevel),
        includesFloodClause: Boolean(f.includesFloodClause),
        includesTheftClause: Boolean(f.includesTheftClause),
        includesGenuineGarage: Boolean(f.includesGenuineGarage),
        lienholderBank: f.lienholderBank?.trim() || null,
        productCategory: f.productCategory || 'Motor',
        autoUw: Boolean(f.autoUw && Number(f.type) === 0),
        note: f.note?.trim() || null
      }
      const r = await api.createPolicy(payload)
      notify(true, 'Đã cấp hợp đồng bảo hiểm mới thành công!')
      nav(`/policies/${r.data.id}`)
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
            <Link to="/policies">Hợp đồng Bảo hiểm</Link>
            <span>/</span>
            <strong>Cấp đơn mới (NĐ 67/2023 + NCB)</strong>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => nav('/policies')}>
            ← Quay lại danh sách
          </button>
        </div>
        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span>Cấp Hợp đồng Bảo hiểm mới</span>
              <Badge text="Full-Page Underwriting Form" css="primary" />
            </h1>
            <div className="ws-subtitle">
              Chọn nhanh từ Danh mục Master (Chủ xe KYC · Phương tiện VIN · Biểu phí NĐ 67 · Ngân hàng thụ hưởng) &amp; tính phí tự động theo thời gian thực.
            </div>
          </div>
          <div className="ws-actions">
            <button type="button" className="btn ghost sm" onClick={() => nav('/quotes')}>Mở Báo giá Đa hãng</button>
            <button type="button" className="btn sm" disabled={busy} onClick={save}>
              {busy ? 'Đang cấp đơn...' : '+ Lưu & Cấp Hợp đồng'}
            </button>
          </div>
        </div>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}

      <form onSubmit={save} className="ws-grid-main-side">
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">1. Chọn nhanh từ Danh mục Master (KYC, Xe VIN &amp; Biểu phí)</h3>
              <span className="muted">Tự động điền thông số chuẩn</span>
            </div>
            <div className="form-grid">
              <div>
                <label>Khách hàng / Chủ xe (Master KYC)</label>
                <select value={f.customerId} onChange={e => pickCustomer(e.target.value)}>
                  <option value="">-- Nhập tay hoặc chọn khách hàng --</option>
                  {customers.map(c => (
                    <option key={c.id} value={c.id}>{c.customerCode} · {c.fullName} ({c.phone || c.identityOrTaxNo})</option>
                  ))}
                </select>
              </div>
              <div>
                <label>Phương tiện &amp; Số khung VIN (Master Xe)</label>
                <select value={f.vehicleId} onChange={e => pickVehicle(e.target.value)}>
                  <option value="">-- Nhập tay hoặc chọn xe --</option>
                  {vehicles.map(v => (
                    <option key={v.id} value={v.id}>
                      {v.plateNumber} · {v.brand} {v.model} ({v.manufactureYear}){v.isBlacklisted ? ' [BLACKLIST]' : ''}
                    </option>
                  ))}
                </select>
              </div>
              <div>
                <label>Biểu phí Sản phẩm NĐ 67 (Master Tariff)</label>
                <select value={selectedTariffId} onChange={e => pickTariff(e.target.value)}>
                  <option value="">-- Chọn gói biểu phí chuẩn --</option>
                  {tariffs.map(t => (
                    <option key={t.id} value={t.id}>{t.productCode} · {t.productName} ({t.baseRatePct}%)</option>
                  ))}
                </select>
              </div>
              <div>
                <label>Tư vấn viên / Đại lý (CCĐL BTC)</label>
                <select value={f.agentId} onChange={e => up('agentId', e.target.value)}>
                  <option value="">-- Chọn tư vấn viên phụ trách --</option>
                  {agents.map(a => (
                    <option key={a.id} value={a.id}>{a.agentCode} · {a.fullName} ({a.channelType})</option>
                  ))}
                </select>
              </div>
            </div>
            {selectedVehicle && (
              <div className={`ws-inline-panel ${selectedVehicle.isBlacklisted ? 'danger' : 'ok'}`} style={{ marginTop: 12, padding: '10px 14px' }}>
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <span>
                    <b>Xe đã chọn:</b> <span className="mono">{selectedVehicle.plateNumber}</span> · VIN: <span className="mono">{selectedVehicle.vinNumber || '—'}</span> · Số máy: <span className="mono">{selectedVehicle.engineNumber || '—'}</span>
                  </span>
                  {selectedVehicle.isBlacklisted && <Badge text={`Cảnh báo Blacklist: ${selectedVehicle.blacklistReason || 'Rủi ro cao'}`} css="danger" />}
                </div>
              </div>
            )}
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">2. Thông tin Chủ xe, Phương tiện &amp; Thời hạn Hiệu lực</h3>
              <span className="muted">Bắt buộc đầy đủ thông số định phí</span>
            </div>
            <div className="form-grid">
              <div><label>Tên khách hàng / Chủ xe *</label><input required value={f.customerName} onChange={e => up('customerName', e.target.value)} placeholder="VD: Nguyễn Văn An" /></div>
              <div><label>Số điện thoại liên hệ</label><input value={f.customerPhone} onChange={e => up('customerPhone', e.target.value)} placeholder="090..." /></div>
              <div><label>Biển số xe / Mã lô *</label><input required value={f.vehiclePlate} onChange={e => up('vehiclePlate', e.target.value)} placeholder="30K-888.66" /></div>
              <div><label>Dòng xe / Mẫu xe</label><input value={f.vehicleModel} onChange={e => up('vehicleModel', e.target.value)} placeholder="Hyundai Tucson 2.0" /></div>
              <div><label>Năm sản xuất</label><input type="number" min="1995" max="2030" value={f.vehicleYear} onChange={e => up('vehicleYear', e.target.value)} /></div>
              <div><label>Số chỗ ngồi</label><input type="number" min="2" max="45" value={f.seatCount} onChange={e => up('seatCount', e.target.value)} /></div>
              <div>
                <label>Mục đích sử dụng</label>
                <select value={f.isCommercialUse ? '1' : '0'} onChange={e => up('isCommercialUse', e.target.value === '1')}>
                  <option value="0">Xe gia đình (Không KDVT)</option>
                  <option value="1">Kinh doanh vận tải (KDVT / Taxi / Công nghệ)</option>
                </select>
              </div>
              <div>
                <label>Phân loại sản phẩm</label>
                <select value={f.productCategory} onChange={e => up('productCategory', e.target.value)}>
                  <option value="Motor">Xe cơ giới (Motor)</option>
                  <option value="MarineCargo">Hàng hóa XNK (Marine Cargo CIF)</option>
                </select>
              </div>
              <div><label>Hiệu lực từ ngày *</label><input type="date" value={f.startDate} onChange={e => up('startDate', e.target.value)} /></div>
              <div><label>Hiệu lực đến ngày *</label><input type="date" value={f.endDate} onChange={e => up('endDate', e.target.value)} /></div>
            </div>
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">3. Gói Bảo hiểm, Khấu trừ, NCB, ĐKBS (Riders) &amp; Ngân hàng Thụ hưởng</h3>
              <span className="muted">Tuân thủ NĐ 67/2023/NĐ-CP &amp; TT67</span>
            </div>
            <div className="form-grid">
              <div>
                <label>Công ty Bảo hiểm *</label>
                <select value={f.insurerId} onChange={e => up('insurerId', e.target.value)}>
                  {insurers.length === 0 && <option value="">-- Chưa có đối tác bảo hiểm --</option>}
                  {insurers.map(i => <option key={i.id} value={i.id}>{i.name} ({i.commissionRatePct}% HH)</option>)}
                </select>
              </div>
              <div>
                <label>Loại hình Bảo hiểm *</label>
                <select value={f.type} onChange={e => up('type', Number(e.target.value))}>
                  {TYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}
                </select>
              </div>
              <div><label>Số tiền bảo hiểm / STBH (₫)</label><input type="number" value={f.sumInsured} onChange={e => up('sumInsured', e.target.value)} /></div>
              <div>
                <label>Mức khấu trừ (Deductible)</label>
                <select value={f.deductibleAmount} onChange={e => up('deductibleAmount', Number(e.target.value))}>
                  <option value={500000}>500.000 ₫ (Tiêu chuẩn)</option>
                  <option value={1000000}>1.000.000 ₫ (-5% phí)</option>
                  <option value={2000000}>2.000.000 ₫ (-10% phí)</option>
                </select>
              </div>
              <div>
                <label>Hệ số NCB (Lịch sử tổn thất)</label>
                <select value={f.ncbLevel} onChange={e => up('ncbLevel', Number(e.target.value))}>
                  <option value={3}>NCB +3 (3 năm không BT: -25%)</option>
                  <option value={2}>NCB +2 (2 năm không BT: -15%)</option>
                  <option value={1}>NCB +1 (1 năm không BT: -10%)</option>
                  <option value={0}>Chuẩn (0%)</option>
                  <option value={-1}>Malus -1 (1 vụ BT: +15%)</option>
                  <option value={-2}>Malus -2 (&gt;= 2 vụ BT: +30%)</option>
                </select>
              </div>
              <div>
                <label>Phí bảo hiểm tổng (₫)</label>
                <input type="number" value={f.premium} onChange={e => up('premium', e.target.value)} />
              </div>
              <div>
                <label>Chọn nhanh Ngân hàng Thụ hưởng</label>
                <select
                  value={banks.some(b => b.bankName === f.lienholderBank) ? f.lienholderBank : ''}
                  onChange={e => up('lienholderBank', e.target.value)}
                >
                  <option value="">-- Không vay ngân hàng / Tự nhập --</option>
                  {banks.map(b => <option key={b.id} value={b.bankName}>{b.bankCode} · {b.bankName}</option>)}
                </select>
              </div>
              <div>
                <label>Ngân hàng Thụ hưởng (Lienholder)</label>
                <input value={f.lienholderBank} onChange={e => up('lienholderBank', e.target.value)} placeholder="VD: BIDV, Vietcombank, Techcombank..." />
              </div>
            </div>

            {Number(f.type) === 1 && (
              <div style={{ marginTop: 14 }}>
                <div className="section-h" style={{ marginTop: 0 }}>Điều khoản Bổ sung (ĐKBS / Riders)</div>
                <div className="ws-grid-2" style={{ gap: 10 }}>
                  <label className="ws-inline-panel" style={{ margin: 0, cursor: 'pointer', padding: '10px 12px', display: 'flex', gap: 10, alignItems: 'flex-start' }}>
                    <input type="checkbox" checked={f.includesFloodClause} onChange={e => up('includesFloodClause', e.target.checked)} style={{ marginTop: 3 }} />
                    <div>
                      <div style={{ fontWeight: 700, color: 'var(--text)' }}>ĐKBS Thủy kích (+0.10%)</div>
                      <div className="muted">Bồi thường hư hỏng động cơ do ngập nước / thủy kích.</div>
                    </div>
                  </label>
                  <label className="ws-inline-panel" style={{ margin: 0, cursor: 'pointer', padding: '10px 12px', display: 'flex', gap: 10, alignItems: 'flex-start' }}>
                    <input type="checkbox" checked={f.includesTheftClause} onChange={e => up('includesTheftClause', e.target.checked)} style={{ marginTop: 3 }} />
                    <div>
                      <div style={{ fontWeight: 700, color: 'var(--text)' }}>ĐKBS Mất cắp bộ phận (+0.10%)</div>
                      <div className="muted">Bảo vệ gương, logo, bánh dự phòng, cụm đèn chính hãng.</div>
                    </div>
                  </label>
                  <label className="ws-inline-panel" style={{ margin: 0, cursor: 'pointer', padding: '10px 12px', display: 'flex', gap: 10, alignItems: 'flex-start' }}>
                    <input type="checkbox" checked={f.includesGenuineGarage} onChange={e => up('includesGenuineGarage', e.target.checked)} style={{ marginTop: 3 }} />
                    <div>
                      <div style={{ fontWeight: 700, color: 'var(--text)' }}>ĐKBS Sửa chữa chính hãng (+0.10%)</div>
                      <div className="muted">Bảo lãnh sửa chữa trực tiếp tại Xưởng dịch vụ ủy quyền OEM.</div>
                    </div>
                  </label>
                  {riders.length > 0 && (
                    <div className="ws-inline-panel" style={{ padding: '10px 12px', background: '#f8fafc' }}>
                      <div style={{ fontWeight: 700, fontSize: 12, color: 'var(--text-secondary)' }}>Danh mục ĐKBS hệ thống ({riders.length})</div>
                      <div className="muted" style={{ marginTop: 3 }}>
                        {riders.slice(0, 3).map(r => `${r.code}: ${r.name}`).join(' · ')}
                      </div>
                    </div>
                  )}
                </div>
              </div>
            )}

            {Number(f.type) === 0 && (
              <label className="row" style={{ marginTop: 12, cursor: 'pointer', color: 'var(--brand)', fontWeight: 600 }}>
                <input type="checkbox" checked={f.autoUw} onChange={e => up('autoUw', e.target.checked)} />
                <span>Bật Auto-UW cho đơn TNDS bắt buộc (tự duyệt thẩm định ngay khi tạo theo NĐ 67/2023)</span>
              </label>
            )}

            <div style={{ marginTop: 12 }}>
              <label>Ghi chú hợp đồng / Điều khoản đặc biệt</label>
              <textarea rows={2} value={f.note} onChange={e => up('note', e.target.value)} placeholder="Ghi chú thẩm định, ảnh 4 góc xe, điều kiện giao nhận..." />
            </div>
          </div>
        </div>

        <aside style={{ display: 'flex', flexDirection: 'column', gap: 14, position: 'sticky', top: 72 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Phân tách Phí trực tiếp (NĐ 67/2023)</h3>
              <Badge text={TYPES[Number(f.type)] || 'Motor'} css="primary" />
            </div>
            <div className="ws-breakdown">
              <div className="ws-breakdown-row">
                <span className="muted">Số tiền bảo hiểm (STBH)</span>
                <strong className="tnum">{fmtMoney(f.sumInsured)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Tỷ lệ phí hiệu dụng</span>
                <strong className="tnum">{calcInfo?.ratePct ? `${calcInfo.ratePct}%` : (Number(f.type) === 0 ? 'Biểu phí NĐ 67' : '—')}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Phí thuần trước VAT</span>
                <strong className="tnum">{fmtMoney(calcInfo?.netPremiumBeforeVat ?? Math.round(Number(f.premium || 0) / 1.1))}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Thuế GTGT (VAT 10%)</span>
                <strong className="tnum">{fmtMoney(calcInfo?.vatAmount ?? (Number(f.premium || 0) - Math.round(Number(f.premium || 0) / 1.1)))}</strong>
              </div>
              {Number(f.type) === 0 && (
                <div className="ws-breakdown-row">
                  <span className="muted">Quỹ BH xe cơ giới (1%)</span>
                  <strong className="tnum">{fmtMoney(calcInfo?.motorFundAmount ?? 0)}</strong>
                </div>
              )}
              <div className="ws-breakdown-row">
                <span className="muted">Mức khấu trừ / NCB</span>
                <strong className="tnum">{fmtMoney(f.deductibleAmount)} · NCB {f.ncbLevel >= 0 ? `+${f.ncbLevel}` : f.ncbLevel}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">ĐKBS đã chọn</span>
                <strong>
                  {[
                    f.includesFloodClause && 'Thủy kích',
                    f.includesTheftClause && 'Mất cắp BP',
                    f.includesGenuineGarage && 'Chính hãng'
                  ].filter(Boolean).join(', ') || 'Tiêu chuẩn'}
                </strong>
              </div>
              <div className="ws-breakdown-row total">
                <span>Tổng phí thanh toán</span>
                <span className="tnum">{fmtMoney(f.premium)}</span>
              </div>
            </div>

            {calcInfo?.formulaNote && (
              <div className="ws-inline-panel ok" style={{ marginTop: 12, padding: '9px 12px', fontSize: 12 }}>
                <b>Công thức định phí:</b> {calcInfo.formulaNote}
              </div>
            )}

            <div style={{ display: 'flex', flexDirection: 'column', gap: 8, marginTop: 14 }}>
              <button type="submit" className="btn" disabled={busy} style={{ width: '100%' }}>
                {busy ? 'Đang lưu hợp đồng...' : '+ Xác nhận Cấp Hợp đồng Bảo hiểm'}
              </button>
              <button type="button" className="btn ghost" onClick={() => nav('/policies')} style={{ width: '100%' }}>
                Hủy &amp; Quay lại danh sách
              </button>
            </div>
          </div>
        </aside>
      </form>
    </div>
  )
}

export function PolicyDetailPage({ notify }) {
  const { id } = useParams()
  const [searchParams, setSearchParams] = useSearchParams()
  const nav = useNavigate()

  if (!id || id === 'new') {
    return <CreatePolicyWorkspace notify={notify} />
  }

  return <ExistingPolicyWorkspace key={id} policyId={Number(id)} initialEdit={searchParams.get('edit') === '1'} initialTab={searchParams.get('tab') || 'info'} onClearParams={() => setSearchParams({}, { replace: true })} notify={notify} nav={nav} />
}

function ExistingPolicyWorkspace({ policyId, initialEdit, initialTab, onClearParams, notify, nav }) {
  const [p, setP] = useState(null)
  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [activeTab, setActiveTab] = useState(POLICY_TABS.some(t => t.key === initialTab) ? initialTab : 'info')
  const [msg, setMsg] = useState(null)

  // Master context for VIN lookup, banks, insurers, riders
  const [vehicleDetail, setVehicleDetail] = useState(null)
  const [insurers, setInsurers] = useState([])
  const [banks, setBanks] = useState([])
  const [endorsements, setEndorsements] = useState([])
  const [commissions, setCommissions] = useState([])
  const [auditLogs, setAuditLogs] = useState([])

  // Inline Edit Mode
  const [editing, setEditing] = useState(initialEdit)
  const [editForm, setEditForm] = useState(null)

  // Inline Cancel & Delete Panels (no nested modals!)
  const [cancelPanelOpen, setCancelPanelOpen] = useState(false)
  const [cancelPreview, setCancelPreview] = useState(null)
  const [cancelReason, setCancelReason] = useState('')
  const [deleteConfirmOpen, setDeleteConfirmOpen] = useState(false)

  // Tab 2: UW & QR verify
  const [uwNote, setUwNote] = useState('')
  const [uwChecks, setUwChecks] = useState({ photos4: true, vinMatch: true, odoChecked: true, noPriorDamage: true })
  const [verifyRes, setVerifyRes] = useState(null)
  const [verifying, setVerifying] = useState(false)

  // Tab 3: Receipt, Void & Inline TT78 XML
  const [payAmt, setPayAmt] = useState('')
  const [payMethod, setPayMethod] = useState('Chuyển khoản')
  const [payRef, setPayRef] = useState('')
  const [voidTarget, setVoidTarget] = useState(null)
  const [voidReason, setVoidReason] = useState('')
  const [xmlPanel, setXmlPanel] = useState({ open: false, receiptId: 0, loading: false, data: null, pushRes: null, pushing: false })

  // Tab 4: Endorsement & Renewal
  const [endorseForm, setEndorseForm] = useState({
    endorsementType: 'PlateNumberUpdate',
    effectiveDate: new Date().toISOString().slice(0, 10),
    newPlate: '',
    newCustomerName: '',
    newSumInsured: '',
    newLienholderBank: '',
    note: ''
  })
  const [renewalContactNote, setRenewalContactNote] = useState('')
  const [renewalOutcome, setRenewalOutcome] = useState('Quan tâm tái tục')
  const [renewNote, setRenewNote] = useState('Tái tục nối tiếp năm mới theo NCB hiện hành')
  const [renewAutoUw, setRenewAutoUw] = useState(false)

  // Tab 5: Quick FNOL
  const [fnolForm, setFnolForm] = useState({
    incidentDate: new Date().toISOString().slice(0, 10),
    garageName: 'MiniService Cầu Giấy',
    claimAmount: '',
    description: ''
  })

  // Tab 6: Audit filter
  const [showAllOrgAudit, setShowAllOrgAudit] = useState(false)

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    notify?.(ok, text)
    setTimeout(() => setMsg(prev => (prev && prev.text === text ? null : prev)), 5000)
  }, [notify])

  const loadRelated = useCallback((pol) => {
    if (!pol) return
    api.policyEndorsements(pol.id).then(r => setEndorsements(Array.isArray(r.data) ? r.data : [])).catch(() => {})
    api.commissions({ q: pol.code, page: 1, pageSize: 50 }).then(r => {
      const items = r.data?.items || []
      setCommissions(items.filter(x => x.policyId === pol.id))
    }).catch(() => {})
    api.masterList('audit-logs', { page: 1, pageSize: 100 }).then(r => setAuditLogs(r.data?.items || [])).catch(() => {})
    if (pol.vehiclePlate) {
      api.masterList('vehicles', { q: pol.vehiclePlate, page: 1, pageSize: 10 }).then(r => {
        const list = r.data?.items || []
        const found = list.find(v => v.id === pol.vehicleId) || list[0] || null
        setVehicleDetail(found)
      }).catch(() => {})
    }
  }, [])

  const load = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      const r = await api.policy(policyId)
      const data = r.data
      setP(data)
      setEditForm({
        customerName: data.customerName || '',
        customerPhone: data.customerPhone || '',
        vehiclePlate: data.vehiclePlate || '',
        vehicleModel: data.vehicleModel || '',
        vehicleYear: data.vehicleYear || new Date().getFullYear(),
        insurerId: data.insurerId || '',
        type: data.type ?? 1,
        sumInsured: data.sumInsured ?? 0,
        premium: data.premium ?? 0,
        startDate: fmtDateInput(data.startDate),
        endDate: fmtDateInput(data.endDate),
        seatCount: data.seatCount ?? 5,
        isCommercialUse: Boolean(data.isCommercialUse),
        deductibleAmount: data.deductibleAmount ?? 500000,
        ncbLevel: data.ncbLevel ?? 0,
        includesFloodClause: Boolean(data.includesFloodClause),
        includesTheftClause: Boolean(data.includesTheftClause),
        includesGenuineGarage: Boolean(data.includesGenuineGarage),
        lienholderBank: data.lienholderBank || '',
        productCategory: data.productCategory || 'Motor',
        note: data.note || ''
      })
      loadRelated(data)
    } catch (e) {
      setLoadErr(e.message || 'Không tải được hợp đồng.')
    } finally {
      setLoading(false)
    }
  }, [policyId, loadRelated])

  useEffect(() => {
    window.scrollTo(0, 0)
    window.getSelection?.()?.removeAllRanges()
    const t = setTimeout(() => window.getSelection?.()?.removeAllRanges(), 60)
    return () => clearTimeout(t)
  }, [policyId])

  useEffect(() => {
    load()
    api.insurers({ isActive: true }).then(r => setInsurers(Array.isArray(r.data) ? r.data : r.data.items || [])).catch(() => {})
    api.masterList('banks', { page: 1, pageSize: 50 }).then(r => setBanks(r.data?.items || [])).catch(() => {})
  }, [load])

  useVinaPageExport({
    screenKey: `ins-policy-${policyId}`,
    title: p ? `Hợp đồng Bảo hiểm ${p.code} — ${p.customerName}` : `Chi tiết Hợp đồng #${policyId}`,
    onExportExcel: () => p ? api.exportCurrentTable(
      'xlsx',
      `Chi tiết Hợp đồng Bảo hiểm ${p.code}`,
      ['Trường thông tin', 'Giá trị'],
      [
        ['Số HĐ', p.code],
        ['Khách hàng', p.customerName],
        ['SĐT', p.customerPhone || '—'],
        ['Biển số / Dòng xe', `${p.vehiclePlate} · ${p.vehicleModel || ''} (${p.vehicleYear})`],
        ['Số khung VIN', vehicleDetail?.vinNumber || '—'],
        ['Hãng BH', p.insurer || '—'],
        ['Loại hình', p.typeText || '—'],
        ['Số tiền bảo hiểm', Number(p.sumInsured || 0)],
        ['Phí bảo hiểm', Number(p.premium || 0)],
        ['Đã thu phí', Number(p.paid || 0)],
        ['Hiệu lực', `${fmtDate(p.startDate)} → ${fmtDate(p.endDate)}`],
        ['Thẩm định UW', p.underwritingText || '—'],
        ['Trạng thái', p.statusText || '—'],
        ['Ngân hàng thụ hưởng', p.lienholderBank || 'Không']
      ],
      `HD_${p.code}`
    ) : api.exportWorkbook(),
    onExportPdf: () => p ? api.previewPolicyCertificate(p.id, p.code) : api.exportSummaryPdf()
  }, [p, vehicleDetail])

  const act = async (fn, okMsg) => {
    try {
      const r = await fn()
      flash(true, r.data?.msg || okMsg || 'Thao tác thành công.')
      await load()
      return r
    } catch (e) {
      flash(false, e.message)
      return null
    }
  }

  const handlePreviewCert = async () => {
    try {
      await api.previewPolicyCertificate(p.id, p.code)
    } catch (e) {
      flash(false, e.message)
    }
  }

  const handleOpenCancelPanel = async () => {
    if (cancelPanelOpen) {
      setCancelPanelOpen(false)
      return
    }
    try {
      const r = await api.cancelPreview(p.id)
      setCancelPreview(r.data)
      setCancelPanelOpen(true)
    } catch (e) {
      flash(false, e.message)
    }
  }

  const handleConfirmCancel = async () => {
    const r = await act(() => api.cancel(p.id, { reason: cancelReason || 'Hủy theo yêu cầu khách hàng' }))
    if (r) setCancelPanelOpen(false)
  }

  const handleDeletePolicy = async () => {
    try {
      const r = await api.deletePolicy(p.id)
      notify(true, r.data?.msg || `Đã xóa hợp đồng ${p.code}.`)
      nav('/policies')
    } catch (e) {
      setDeleteConfirmOpen(false)
      flash(false, e.message)
    }
  }

  const handleSaveEdit = async () => {
    if (!editForm) return
    const payload = {
      ...editForm,
      insurerId: Number(editForm.insurerId),
      type: Number(editForm.type),
      vehicleYear: Number(editForm.vehicleYear),
      sumInsured: Number(editForm.sumInsured),
      premium: Number(editForm.premium),
      seatCount: Number(editForm.seatCount),
      deductibleAmount: Number(editForm.deductibleAmount),
      ncbLevel: Number(editForm.ncbLevel)
    }
    const r = await act(() => api.updatePolicy(p.id, payload), `Đã cập nhật hợp đồng ${p.code}.`)
    if (r) {
      setEditing(false)
      onClearParams?.()
    }
  }

  const handleVerifyQr = async () => {
    setVerifying(true)
    try {
      const r = await api.verifyCert(p.code, p.certificateQrToken || '')
      setVerifyRes(r.data)
    } catch (e) {
      setVerifyRes({ valid: false, error: e.message })
    } finally {
      setVerifying(false)
    }
  }

  const openInlineXml = async (receiptId) => {
    setXmlPanel({ open: true, receiptId, loading: true, data: null, pushRes: null, pushing: false })
    try {
      const r = await api.tt78Xml(receiptId)
      setXmlPanel({ open: true, receiptId, loading: false, data: r.data, pushRes: null, pushing: false })
    } catch (e) {
      setXmlPanel(prev => ({ ...prev, loading: false }))
      flash(false, e.message)
    }
  }

  const pushInlineHilo = async () => {
    setXmlPanel(prev => ({ ...prev, pushing: true }))
    try {
      const r = await api.pushHiloUat(xmlPanel.receiptId)
      setXmlPanel(prev => ({
        ...prev,
        pushing: false,
        pushRes: { ok: true, text: `${r.data.hiloStatus} · Mã tra cứu: ${r.data.lookupCode} · Số HĐ: ${r.data.invoiceNo}` }
      }))
      flash(true, 'Đã đẩy kiểm thử XML TT78 2.1.0 sang Hilo CQT UAT thành công.')
      load()
    } catch (e) {
      setXmlPanel(prev => ({ ...prev, pushing: false, pushRes: { ok: false, text: e.message } }))
      flash(false, e.message)
    }
  }

  const handleCreateEndorsement = async () => {
    const r = await act(() => api.createEndorsement(p.id, {
      endorsementType: endorseForm.endorsementType,
      effectiveDate: endorseForm.effectiveDate || null,
      newPlate: endorseForm.newPlate || null,
      newCustomerName: endorseForm.newCustomerName || null,
      newSumInsured: endorseForm.newSumInsured ? Number(endorseForm.newSumInsured) : null,
      newLienholderBank: endorseForm.newLienholderBank || null,
      note: endorseForm.note || null
    }), 'Đã tạo phụ lục SĐBS mới.')
    if (r) {
      setEndorseForm({
        endorsementType: 'PlateNumberUpdate',
        effectiveDate: new Date().toISOString().slice(0, 10),
        newPlate: '',
        newCustomerName: '',
        newSumInsured: '',
        newLienholderBank: '',
        note: ''
      })
    }
  }

  const handleRenewNow = async () => {
    try {
      const r = await api.renewPolicy(p.id, { autoApproveUw: renewAutoUw, note: renewNote })
      notify(true, r.data?.msg || 'Đã tạo hợp đồng tái tục mới.')
      if (r.data?.newPolicyId) nav(`/policies/${r.data.newPolicyId}`)
      else load()
    } catch (e) {
      flash(false, e.message)
    }
  }

  const handleFileFnol = async () => {
    if (!fnolForm.description.trim() || Number(fnolForm.claimAmount) <= 0) {
      flash(false, 'Cần nhập mô tả sự cố và số tiền yêu cầu bồi thường > 0.')
      return
    }
    try {
      const r = await api.fileClaim(p.id, {
        incidentDate: fnolForm.incidentDate,
        description: fnolForm.description.trim(),
        claimAmount: Number(fnolForm.claimAmount),
        garageName: fnolForm.garageName?.trim() || null
      })
      notify(true, 'Đã tiếp nhận hồ sơ FNOL mới!')
      if (r.data?.id) nav(`/claims/${r.data.id}`)
      else load()
    } catch (e) {
      flash(false, e.message)
    }
  }

  const filteredAudits = useMemo(() => {
    if (!p) return []
    const matched = auditLogs.filter(a =>
      (a.entityName?.toLowerCase().includes('policy') && String(a.entityId) === String(p.id))
      || (a.summary && a.summary.includes(p.code))
    )
    return showAllOrgAudit ? auditLogs.slice(0, 30) : matched
  }, [auditLogs, p, showAllOrgAudit])

  if (loading && !p) {
    return (
      <div className="ws-page">
        <div className="card"><span className="muted">Đang tải không gian Hợp đồng Bảo hiểm #{policyId}...</span></div>
      </div>
    )
  }

  if (loadErr || !p) {
    return (
      <div className="ws-page">
        <div className="card">
          <Flash msg={{ ok: false, text: loadErr || 'Không tìm thấy hợp đồng bảo hiểm.' }} />
          <button type="button" className="btn ghost sm" onClick={() => nav('/policies')}>← Quay lại danh sách Hợp đồng</button>
        </div>
      </div>
    )
  }

  const remainingFee = Math.max(0, Number(p.premium || 0) - Number(p.paid || 0))
  const stepIdx = p.status === 1 ? (p.claims.length > 0 ? 3 : 2) : (p.underwritingStatus === 1 ? 1 : 0)
  const uwNoteSummary = [
    uwChecks.photos4 && 'Đủ 4 góc ảnh',
    uwChecks.vinMatch && 'Khớp VIN/ĐK',
    uwChecks.odoChecked && 'Khớp Odo',
    uwChecks.noPriorDamage && 'Không tổn thất cũ',
    uwNote.trim()
  ].filter(Boolean).join(' · ')

  return (
    <div className="ws-page">
      {/* HEADER & ACTION BAR */}
      <div className="ws-header">
        <div className="ws-breadcrumb-row">
          <div className="ws-breadcrumb">
            <Link to="/">MiniInsurance</Link>
            <span>/</span>
            <Link to="/policies">Hợp đồng Bảo hiểm</Link>
            <span>/</span>
            <strong className="mono">{p.code}</strong>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => nav('/policies')}>
              ← Quay lại danh sách
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav('/policies/new')}>
              + Cấp đơn mới
            </button>
          </div>
        </div>

        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span className="mono">{p.code}</span>
              <span>— {p.customerName}</span>
              <Badge text={p.statusText} css={p.statusCss} />
              <span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span>
            </h1>
            <div className="ws-subtitle">
              <span className="mono" style={{ fontWeight: 700, color: 'var(--text)' }}>{p.vehiclePlate}</span>
              <span>· {p.vehicleModel || '—'} ({p.vehicleYear})</span>
              <span>· Hãng BH: <b>{p.insurer}</b></span>
              <Badge text={p.typeText} css="primary" />
              <Badge text={p.categoryText} css="secondary" />
              {p.lienholderBank && <Badge text={`Thụ hưởng NH: ${p.lienholderBank}`} css="warning" />}
            </div>
          </div>

          <div className="ws-actions">
            {p.underwritingStatus === 0 && p.status !== 3 && (
              <button
                type="button"
                className="btn success sm"
                onClick={() => act(() => api.underwrite(p.id, { approve: true, by: 'Thẩm định viên (UW)', note: uwNoteSummary || 'Đủ điều kiện cấp đơn' }))}
              >
                ✓ Duyệt Thẩm định (UW)
              </button>
            )}
            <button type="button" className="btn ghost sm" onClick={handlePreviewCert}>
              <Icon name="printer" size={14} /><span>In Giấy chứng nhận A4</span>
            </button>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => { setActiveTab('info'); setEditing(v => !v) }}
            >
              <Icon name="edit" size={14} /><span>{editing ? 'Đóng chỉnh sửa' : 'Chỉnh sửa HĐ'}</span>
            </button>
            {p.status !== 3 && (
              <button type="button" className="btn danger sm" onClick={handleOpenCancelPanel}>
                Hủy &amp; Hoàn phí
              </button>
            )}
            {p.status === 0 && p.receipts.length === 0 && p.claims.length === 0 && (
              <button type="button" className="btn ghost sm" style={{ color: 'var(--err)', borderColor: 'var(--err-border)' }} onClick={() => setDeleteConfirmOpen(v => !v)}>
                Xóa HĐ
              </button>
            )}
          </div>
        </div>

        <WorkflowStepper
          steps={['1. Tạo HĐ & Tính phí', '2. Thẩm định (UW)', '3. Thu phí & Kích hoạt', '4. Bồi thường & Tái tục']}
          currentIdx={stepIdx}
          onSelectStep={(idx) => {
            const tabMap = ['info', 'uw', 'receipts', 'claims']
            setActiveTab(tabMap[idx] || 'info')
          }}
        />
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* INLINE CANCEL PANEL (NO NESTED MODAL) */}
      {cancelPanelOpen && cancelPreview && (
        <div className="ws-inline-panel danger">
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
            <strong style={{ fontSize: 14.5, color: 'var(--err)' }}>
              Xác nhận Hủy Hợp đồng &amp; Hoàn phí ngắn hạn — {cancelPreview.policyCode}
            </strong>
            <button type="button" className="btn gray xs" onClick={() => setCancelPanelOpen(false)}>Đóng</button>
          </div>
          <div className="dl">
            <div className="dl-item"><span className="k">Đã thu phí</span><span className="v tnum">{fmtMoney(cancelPreview.paidAmount)}</span></div>
            <div className="dl-item"><span className="k">Thời hạn còn lại</span><span className="v">{cancelPreview.remainingDays} / {cancelPreview.totalDays} ngày</span></div>
            <div className="dl-item"><span className="k">Tỷ lệ hoàn ngắn hạn</span><span className="v">{cancelPreview.shortRateFactorPct}%</span></div>
            <div className="dl-item"><span className="k">Số tiền hoàn dự kiến</span><span className="v tnum" style={{ color: 'var(--brand)' }}><b>{fmtMoney(cancelPreview.refundAmount)}</b></span></div>
          </div>
          <div className="muted" style={{ marginBottom: 10 }}>{cancelPreview.message}</div>
          <div className="row">
            <input
              style={{ flex: 1, minWidth: 220 }}
              value={cancelReason}
              onChange={e => setCancelReason(e.target.value)}
              placeholder="Nhập lý do hủy hợp đồng (VD: Khách bán xe / Chấm dứt trước hạn)..."
            />
            <button type="button" className="btn danger sm" onClick={handleConfirmCancel}>Xác nhận Hủy Hợp đồng</button>
            <button type="button" className="btn gray sm" onClick={() => setCancelPanelOpen(false)}>Bỏ qua</button>
          </div>
        </div>
      )}

      {/* INLINE DELETE CONFIRM BAR */}
      {deleteConfirmOpen && (
        <div className="ws-inline-panel danger">
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <span>Bạn có chắc muốn xóa vĩnh viễn hợp đồng nháp <b className="mono">{p.code}</b> ({p.customerName})?</span>
            <div className="row">
              <button type="button" className="btn gray xs" onClick={() => setDeleteConfirmOpen(false)}>Hủy</button>
              <button type="button" className="btn danger xs" onClick={handleDeletePolicy}>Xác nhận Xóa</button>
            </div>
          </div>
        </div>
      )}

      {/* 4 KPI CARDS */}
      <div className="ws-kpi-4">
        <div className="ws-kpi-card">
          <span className="k-label">Số tiền bảo hiểm (STBH)</span>
          <span className="k-val">{fmtMoney(p.sumInsured)}</span>
          <span className="k-sub">{p.typeText} · Khấu trừ {fmtMoney(p.deductibleAmount)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Tổng phí Bảo hiểm</span>
          <span className="k-val" style={{ color: 'var(--brand)' }}>{fmtMoney(p.premium)}</span>
          <span className="k-sub">Thuần {fmtMoney(p.netPremiumBeforeVat)} + VAT {fmtMoney(p.vatAmount)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Thực thu / Còn phải thu</span>
          <span className="k-val" style={{ color: remainingFee === 0 ? 'var(--ok)' : 'var(--warn)' }}>{fmtMoney(p.paid)}</span>
          <span className="k-sub">Còn lại: <b>{fmtMoney(remainingFee)}</b> · {p.receipts.length} biên nhận</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Thời hạn &amp; Bồi thường</span>
          <span className="k-val" style={{ color: (p.daysToExpiry ?? 0) <= 30 && p.status === 1 ? 'var(--warn)' : 'var(--text)' }}>
            {p.status === 3 ? 'Đã hủy' : `${p.daysToExpiry ?? 0} ngày`}
          </span>
          <span className="k-sub">{fmtDate(p.startDate)} → {fmtDate(p.endDate)} · {p.claims.length} hồ sơ BT</span>
        </div>
      </div>

      {/* 6 STRUCTURED TABS */}
      <div className="ws-tabs-bar" role="tablist" aria-label="Phân vùng chi tiết hợp đồng bảo hiểm">
        {POLICY_TABS.map(tab => {
          const count =
            tab.key === 'receipts' ? p.receipts.length :
            tab.key === 'endorsements' ? endorsements.length :
            tab.key === 'claims' ? p.claims.length :
            tab.key === 'commission' ? commissions.length : null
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

      {/* TAB 1: THÔNG TIN HĐ, XE VIN & ĐKBS (RIDERS) */}
      {activeTab === 'info' && (
        <div className="ws-page">
          {editing && editForm ? (
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Chỉnh sửa thông tin Hợp đồng {p.code}</h3>
                <div className="row">
                  <button type="button" className="btn gray sm" onClick={() => { setEditing(false); onClearParams?.() }}>Hủy</button>
                  <button type="button" className="btn sm" onClick={handleSaveEdit}>Lưu thay đổi</button>
                </div>
              </div>
              <div className="form-grid">
                <div><label>Khách hàng *</label><input value={editForm.customerName} onChange={e => setEditForm(s => ({ ...s, customerName: e.target.value }))} /></div>
                <div><label>SĐT khách hàng</label><input value={editForm.customerPhone} onChange={e => setEditForm(s => ({ ...s, customerPhone: e.target.value }))} /></div>
                <div><label>Biển số xe *</label><input value={editForm.vehiclePlate} onChange={e => setEditForm(s => ({ ...s, vehiclePlate: e.target.value }))} /></div>
                <div><label>Dòng xe</label><input value={editForm.vehicleModel} onChange={e => setEditForm(s => ({ ...s, vehicleModel: e.target.value }))} /></div>
                <div><label>Năm sản xuất</label><input type="number" value={editForm.vehicleYear} onChange={e => setEditForm(s => ({ ...s, vehicleYear: e.target.value }))} /></div>
                <div>
                  <label>Công ty BH</label>
                  <select value={editForm.insurerId} onChange={e => setEditForm(s => ({ ...s, insurerId: e.target.value }))}>
                    {insurers.length === 0 && <option value="">-- Chưa có đối tác bảo hiểm --</option>}
                    {insurers.map(i => <option key={i.id} value={i.id}>{i.name}</option>)}
                  </select>
                </div>
                <div>
                  <label>Loại hình BH</label>
                  <select value={editForm.type} onChange={e => setEditForm(s => ({ ...s, type: Number(e.target.value) }))}>
                    {TYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}
                  </select>
                </div>
                <div><label>Số chỗ ngồi</label><input type="number" value={editForm.seatCount} onChange={e => setEditForm(s => ({ ...s, seatCount: e.target.value }))} /></div>
                <div>
                  <label>Mục đích sử dụng</label>
                  <select value={editForm.isCommercialUse ? '1' : '0'} onChange={e => setEditForm(s => ({ ...s, isCommercialUse: e.target.value === '1' }))}>
                    <option value="0">Xe gia đình (Không KDVT)</option>
                    <option value="1">Kinh doanh vận tải (KDVT)</option>
                  </select>
                </div>
                <div><label>Số tiền bảo hiểm (₫)</label><input type="number" value={editForm.sumInsured} onChange={e => setEditForm(s => ({ ...s, sumInsured: e.target.value }))} /></div>
                <div><label>Phí bảo hiểm (₫)</label><input type="number" value={editForm.premium} onChange={e => setEditForm(s => ({ ...s, premium: e.target.value }))} /></div>
                <div><label>Mức khấu trừ (₫)</label><input type="number" value={editForm.deductibleAmount} onChange={e => setEditForm(s => ({ ...s, deductibleAmount: e.target.value }))} /></div>
                <div><label>Hiệu lực từ</label><input type="date" value={editForm.startDate} onChange={e => setEditForm(s => ({ ...s, startDate: e.target.value }))} /></div>
                <div><label>Hiệu lực đến</label><input type="date" value={editForm.endDate} onChange={e => setEditForm(s => ({ ...s, endDate: e.target.value }))} /></div>
                <div>
                  <label>Ngân hàng thụ hưởng (Lienholder)</label>
                  <input data-allow-datalist="true" value={editForm.lienholderBank} onChange={e => setEditForm(s => ({ ...s, lienholderBank: e.target.value }))} list="lienholder-banks-dl" />
                  <datalist id="lienholder-banks-dl">
                    {banks.map(b => <option key={b.id} value={b.bankName} />)}
                  </datalist>
                </div>
                <div>
                  <label>Danh mục sản phẩm</label>
                  <select value={editForm.productCategory} onChange={e => setEditForm(s => ({ ...s, productCategory: e.target.value }))}>
                    <option value="Motor">Xe cơ giới (Motor)</option>
                    <option value="MarineCargo">Hàng hóa XNK (CIF)</option>
                  </select>
                </div>
              </div>
              <div className="row" style={{ marginTop: 12 }}>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={editForm.includesFloodClause} onChange={e => setEditForm(s => ({ ...s, includesFloodClause: e.target.checked }))} /><span>ĐKBS Thủy kích</span></label>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={editForm.includesTheftClause} onChange={e => setEditForm(s => ({ ...s, includesTheftClause: e.target.checked }))} /><span>ĐKBS Mất cắp bộ phận</span></label>
                <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={editForm.includesGenuineGarage} onChange={e => setEditForm(s => ({ ...s, includesGenuineGarage: e.target.checked }))} /><span>ĐKBS Sửa chữa chính hãng</span></label>
              </div>
              <div style={{ marginTop: 12 }}>
                <label>Ghi chú hợp đồng</label>
                <textarea rows={2} value={editForm.note} onChange={e => setEditForm(s => ({ ...s, note: e.target.value }))} />
              </div>
            </div>
          ) : (
            <div className="ws-grid-2">
              <div className="card" style={{ marginBottom: 0 }}>
                <div className="card-header">
                  <h3 className="card-title">Hồ sơ Chủ xe (KYC) &amp; Phương tiện VIN</h3>
                  <Badge text={p.categoryText} css="info" />
                </div>
                <div className="dl">
                  <div className="dl-item"><span className="k">Chủ xe / Người được BH</span><span className="v">{p.customerName}</span></div>
                  <div className="dl-item"><span className="k">Số điện thoại</span><span className="v mono">{p.customerPhone || '—'}</span></div>
                  <div className="dl-item"><span className="k">Biển số xe</span><span className="v mono">{p.vehiclePlate}</span></div>
                  <div className="dl-item"><span className="k">Dòng xe / Năm SX</span><span className="v">{p.vehicleModel || '—'} ({p.vehicleYear})</span></div>
                  <div className="dl-item"><span className="k">Số khung (VIN)</span><span className="v mono">{vehicleDetail?.vinNumber || 'Chưa liên kết Master Xe'}</span></div>
                  <div className="dl-item"><span className="k">Số máy (Engine No)</span><span className="v mono">{vehicleDetail?.engineNumber || '—'}</span></div>
                  <div className="dl-item"><span className="k">Số chỗ / Mục đích</span><span className="v">{p.seatCount} chỗ · {p.isCommercialUse ? 'Kinh doanh vận tải (KDVT)' : 'Xe gia đình (Không KDVT)'}</span></div>
                  <div className="dl-item"><span className="k">Ngân hàng thụ hưởng</span><span className="v">{p.lienholderBank || 'Không thụ hưởng ngân hàng'}</span></div>
                </div>
                {p.note && (
                  <div className="ws-inline-panel" style={{ padding: '10px 12px', background: '#f8fafc' }}>
                    <div className="muted" style={{ fontWeight: 700, textTransform: 'uppercase', fontSize: 10.5 }}>Ghi chú hợp đồng</div>
                    <div style={{ marginTop: 3 }}>{p.note}</div>
                  </div>
                )}
              </div>

              <div className="card" style={{ marginBottom: 0 }}>
                <div className="card-header">
                  <h3 className="card-title">Điều khoản Bảo hiểm, ĐKBS (Riders) &amp; Cấu trúc Phí</h3>
                  <Badge text={`NCB ${p.ncbLevel >= 0 ? `+${p.ncbLevel}` : p.ncbLevel}`} css={p.ncbLevel > 0 ? 'success' : p.ncbLevel < 0 ? 'danger' : 'secondary'} />
                </div>
                <div className="dl">
                  <div className="dl-item"><span className="k">Công ty Bảo hiểm</span><span className="v">{p.insurer}</span></div>
                  <div className="dl-item"><span className="k">Loại hình nghiệp vụ</span><span className="v">{p.typeText}</span></div>
                  <div className="dl-item"><span className="k">Hiệu lực hợp đồng</span><span className="v">{fmtDate(p.startDate)} → {fmtDate(p.endDate)}</span></div>
                  <div className="dl-item"><span className="k">Mức khấu trừ (Deductible)</span><span className="v tnum">{fmtMoney(p.deductibleAmount)}</span></div>
                  <div className="dl-item"><span className="k">Phí thuần trước VAT</span><span className="v tnum">{fmtMoney(p.netPremiumBeforeVat)}</span></div>
                  <div className="dl-item"><span className="k">Thuế GTGT (VAT) / Quỹ 1%</span><span className="v tnum">{fmtMoney(p.vatAmount)} / {fmtMoney(p.motorFundAmount)}</span></div>
                </div>
                <div className="section-h">Điều khoản Bổ sung (ĐKBS / Riders)</div>
                <div className="row" style={{ gap: 8 }}>
                  <Badge text={`${p.includesFloodClause ? '✓' : '—'} ĐKBS Thủy kích (+0.10%)`} css={p.includesFloodClause ? 'success' : 'secondary'} />
                  <Badge text={`${p.includesTheftClause ? '✓' : '—'} Mất cắp bộ phận (+0.10%)`} css={p.includesTheftClause ? 'success' : 'secondary'} />
                  <Badge text={`${p.includesGenuineGarage ? '✓' : '—'} Sửa chữa chính hãng (+0.10%)`} css={p.includesGenuineGarage ? 'success' : 'secondary'} />
                </div>
                {p.parentPolicyId && (
                  <div className="ws-inline-panel ok" style={{ marginTop: 12, padding: '9px 12px' }}>
                    Hợp đồng tái tục từ HĐ gốc:{' '}
                    <button type="button" className="code-link" onClick={() => nav(`/policies/${p.parentPolicyId}`)}>
                      Xem HĐ gốc #{p.parentPolicyId} →
                    </button>
                  </div>
                )}
                {p.status === 3 && (
                  <div className="ws-inline-panel danger" style={{ marginTop: 12, padding: '10px 12px' }}>
                    <strong>Hợp đồng đã hủy ngày {fmtDate(p.cancelledAt)}</strong>
                    <div className="muted">Lý do: {p.cancelReason || '—'} · Hoàn phí: <b>{fmtMoney(p.refundAmount)}</b></div>
                  </div>
                )}
              </div>
            </div>
          )}
        </div>
      )}

      {/* TAB 2: THẨM ĐỊNH (UW) & GIẤY CHỨNG NHẬN QR */}
      {activeTab === 'uw' && (
        <div className="ws-grid-main-side">
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Cổng Kiểm soát Thẩm định Rủi ro (Underwriting Gate)</h3>
              <span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span>
            </div>

            <div className="dl">
              <div className="dl-item"><span className="k">Trạng thái UW</span><span className="v">{p.underwritingText}</span></div>
              <div className="dl-item"><span className="k">Thẩm định viên</span><span className="v">{p.underwrittenBy || 'Chưa thẩm định'}</span></div>
              <div className="dl-item"><span className="k">Thời điểm duyệt</span><span className="v">{fmtDate(p.underwrittenAt)}</span></div>
              <div className="dl-item"><span className="k">Ghi chú thẩm định</span><span className="v">{p.underwritingNote || '—'}</span></div>
            </div>

            {p.underwritingStatus === 0 && p.status !== 3 ? (
              <div className="ws-inline-panel warn" style={{ marginTop: 10 }}>
                <div style={{ fontWeight: 700, marginBottom: 8 }}>Checklist Thẩm định trước khi Cấp đơn (Anti-Bypass UW)</div>
                <div className="ws-grid-2" style={{ gap: 8, marginBottom: 12 }}>
                  <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={uwChecks.photos4} onChange={e => setUwChecks(s => ({ ...s, photos4: e.target.checked }))} /><span>Đủ ảnh 4 góc xe &amp; kính lái</span></label>
                  <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={uwChecks.vinMatch} onChange={e => setUwChecks(s => ({ ...s, vinMatch: e.target.checked }))} /><span>Khớp Số khung VIN &amp; Giấy đăng ký</span></label>
                  <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={uwChecks.odoChecked} onChange={e => setUwChecks(s => ({ ...s, odoChecked: e.target.checked }))} /><span>Đã kiểm tra đồng hồ Odo &amp; Đăng kiểm</span></label>
                  <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={uwChecks.noPriorDamage} onChange={e => setUwChecks(s => ({ ...s, noPriorDamage: e.target.checked }))} /><span>Xác nhận xe không có tổn thất cũ chưa sửa</span></label>
                </div>
                <div style={{ marginBottom: 10 }}>
                  <label>Nhận xét thẩm định viên</label>
                  <input value={uwNote} onChange={e => setUwNote(e.target.value)} placeholder="VD: Xe mới nguyên bản, khớp hồ sơ KYC & VIN..." />
                </div>
                <div className="row">
                  <button
                    type="button"
                    className="btn success sm"
                    onClick={() => act(() => api.underwrite(p.id, { approve: true, by: 'Thẩm định viên (UW)', note: uwNoteSummary || 'Đủ điều kiện cấp đơn' }))}
                  >
                    ✓ Phê duyệt Thẩm định (UW Approved)
                  </button>
                  <button
                    type="button"
                    className="btn danger sm"
                    onClick={() => act(() => api.underwrite(p.id, { approve: false, by: 'Thẩm định viên (UW)', note: uwNote || 'Không đạt tiêu chuẩn rủi ro' }))}
                  >
                    ✕ Từ chối Thẩm định
                  </button>
                </div>
              </div>
            ) : (
              <div className={`ws-inline-panel ${p.underwritingStatus === 1 ? 'ok' : 'danger'}`} style={{ marginTop: 10 }}>
                <strong>{p.underwritingStatus === 1 ? '✓ Hợp đồng đã vượt qua Cổng Thẩm định (UW Approved).' : '✕ Hợp đồng bị từ chối thẩm định.'}</strong>
                <div className="muted" style={{ marginTop: 4 }}>
                  Hồ sơ đã được khóa kết quả thẩm định để đảm bảo nguyên tắc Anti-Bypass UW. Bạn có thể in Giấy chứng nhận A4 hoặc kiểm định QR trực tiếp bên phải.
                </div>
                <div className="row" style={{ marginTop: 10 }}>
                  <button type="button" className="btn sm" onClick={handlePreviewCert}>
                    <Icon name="printer" size={14} /><span>Xem trước &amp; In Giấy chứng nhận A4 (.pdf)</span>
                  </button>
                </div>
              </div>
            )}
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Giấy chứng nhận Điện tử &amp; Mã QR Tra cứu</h3>
              <span className="muted">Bấm QR để phóng to</span>
            </div>
            <PolicyQrCard policy={p} onVerify={handleVerifyQr} verifyRes={verifyRes} verifying={verifying} />
          </div>
        </div>
      )}

      {/* TAB 3: THU PHÍ, BIÊN NHẬN & XML TT78 */}
      {activeTab === 'receipts' && (
        <div className="ws-page">
          {p.status === 0 && p.underwritingStatus !== 2 && (
            <div className={`ws-inline-panel ${p.underwritingStatus === 0 ? 'warn' : 'ok'}`}>
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                <strong>Ghi nhận Thu phí Bảo hiểm {p.underwritingStatus === 0 ? '(Tạm thu Deposit On-Hold)' : '& Kích hoạt Hiệu lực'}</strong>
                <span className="muted">Còn phải thu: <b className="tnum">{fmtMoney(remainingFee)}</b></span>
              </div>
              {p.underwritingStatus === 0 && (
                <div className="muted" style={{ color: 'var(--warn)', marginBottom: 10 }}>
                  Lưu ý Anti-Bypass UW: Hợp đồng đang Chờ thẩm định. Khoản thu sẽ lưu dưới dạng <b>DepositOnHold</b> và chỉ tự kích hoạt khi UW Approved.
                </div>
              )}
              <div className="form-grid">
                <div>
                  <label>Số tiền thu (₫)</label>
                  <input type="number" value={payAmt} onChange={e => setPayAmt(e.target.value)} placeholder={String(remainingFee)} />
                </div>
                <div>
                  <label>Hình thức thanh toán</label>
                  <select value={payMethod} onChange={e => setPayMethod(e.target.value)}>
                    <option value="Chuyển khoản">Chuyển khoản ngân hàng</option>
                    <option value="VietQR">VietQR Napas 24/7</option>
                    <option value="Tiền mặt">Tiền mặt tại quầy</option>
                  </select>
                </div>
                <div>
                  <label>Mã giao dịch / Số chứng từ</label>
                  <input value={payRef} onChange={e => setPayRef(e.target.value)} placeholder="VD: FT26120988..." />
                </div>
                <div style={{ alignSelf: 'flex-end' }}>
                  <button
                    type="button"
                    className="btn sm"
                    style={{ width: '100%' }}
                    onClick={() => act(async () => {
                      const amt = Number(payAmt || remainingFee)
                      const r = await api.receipt(p.id, { amount: amt, method: payMethod, referenceNo: payRef || null })
                      setPayAmt('')
                      setPayRef('')
                      return r
                    }, 'Đã ghi nhận biên nhận thu phí.')}
                  >
                    + Ghi nhận Thu phí
                  </button>
                </div>
              </div>
            </div>
          )}

          {voidTarget && (
            <div className="ws-inline-panel danger">
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                <strong style={{ color: 'var(--err)' }}>Đảo / Void Biên nhận #{voidTarget.id} ({fmtMoney(voidTarget.amount)})</strong>
                <button type="button" className="btn gray xs" onClick={() => setVoidTarget(null)}>Đóng</button>
              </div>
              <div className="muted" style={{ marginBottom: 8 }}>
                Biên nhận sẽ được đánh dấu <b>Đã Void</b> (không xóa khỏi sổ kế toán) và tự động tạo bút toán thu hồi hoa hồng (Clawback) nếu phát sinh.
              </div>
              <div className="row">
                <input style={{ flex: 1, minWidth: 220 }} value={voidReason} onChange={e => setVoidReason(e.target.value)} placeholder="Lý do đảo biên nhận (VD: Nhập nhầm phương thức / số tiền)..." />
                <button
                  type="button"
                  className="btn danger sm"
                  onClick={async () => {
                    const r = await act(() => api.voidReceipt(voidTarget.id, { by: 'Kế toán trưởng', reason: voidReason || 'Đảo bút toán thu phí nhập sai' }))
                    if (r) { setVoidTarget(null); setVoidReason('') }
                  }}
                >
                  Xác nhận Void
                </button>
              </div>
            </div>
          )}

          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">Danh sách Biên nhận Thu / Hoàn phí ({p.receipts.length})</h3>
              <button type="button" className="btn ghost sm" onClick={() => openInlineXml(p.receipts.find(r => !r.isVoided && r.amount > 0)?.id || 0)}>
                Xem XML TT78 / Hilo mới nhất
              </button>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Mã BN</th>
                    <th>Ngày ghi nhận</th>
                    <th>Phân loại</th>
                    <th>Hình thức / Tham chiếu</th>
                    <th>Số HĐĐT / Mã tra cứu</th>
                    <th className="right">Số tiền</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {p.receipts.map((r, i) => (
                    <tr key={r.id || i} style={r.isVoided ? { opacity: 0.58, textDecoration: 'line-through' } : undefined}>
                      <td className="mono">#{r.id}</td>
                      <td>{fmtDate(r.paidAt)}</td>
                      <td>
                        <Badge
                          text={r.isVoided ? 'Đã Void' : (r.receiptType || 'Payment')}
                          css={r.isVoided ? 'danger' : r.receiptType === 'DepositOnHold' ? 'warning' : r.receiptType === 'Refund' ? 'danger' : 'success'}
                        />
                      </td>
                      <td>
                        <div>{r.method}</div>
                        {r.referenceNo && <div className="muted mono">{r.referenceNo}</div>}
                        {r.voidReason && <div className="muted" style={{ color: 'var(--err)' }}>Void: {r.voidReason}</div>}
                      </td>
                      <td>
                        {r.einvoiceNo ? (
                          <div>
                            <div className="mono"><b>{r.einvoiceNo}</b></div>
                            <div className="muted mono">{r.einvoiceLookupCode}</div>
                          </div>
                        ) : <span className="muted">Chưa phát hành Hilo</span>}
                      </td>
                      <td className="right tnum"><b>{fmtMoney(r.amount)}</b></td>
                      <td>
                        <div className="row" style={{ gap: 4, flexWrap: 'nowrap' }}>
                          {!r.isVoided && r.amount > 0 && (
                            <>
                              <button type="button" className="btn ghost xs" onClick={() => openInlineXml(r.id)}>XML TT78</button>
                              <button type="button" className="btn danger xs" onClick={() => { setVoidTarget(r); setVoidReason('') }}>Void</button>
                            </>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                  {p.receipts.length === 0 && (
                    <tr><td colSpan={7} className="muted">Chưa có biên nhận thu phí nào cho hợp đồng này.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {/* INLINE TT78 XML 2.1.0 + HILO UAT PANEL */}
          {xmlPanel.open && (
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Hóa đơn Điện tử Thông tư 78/2021 (XML 2.1.0 + XAdES-BES + Hilo UAT)</h3>
                <div className="row">
                  <button type="button" className="btn ghost xs" onClick={() => api.downloadTt78Xml(xmlPanel.receiptId).catch(e => flash(false, e.message))}>
                    Tải tệp .XML
                  </button>
                  <button type="button" className="btn xs" disabled={xmlPanel.pushing || !xmlPanel.data} onClick={pushInlineHilo}>
                    {xmlPanel.pushing ? 'Đang gửi Hilo...' : 'Đẩy kiểm thử Hilo UAT'}
                  </button>
                  <button type="button" className="btn gray xs" onClick={() => setXmlPanel(s => ({ ...s, open: false }))}>Thu gọn</button>
                </div>
              </div>
              {xmlPanel.loading || !xmlPanel.data ? (
                <div className="muted">Đang khởi tạo XML chuẩn TT78 2.1.0...</div>
              ) : (
                <>
                  <Flash msg={xmlPanel.pushRes} onClose={() => setXmlPanel(s => ({ ...s, pushRes: null }))} />
                  <div className="dl">
                    <div className="dl-item"><span className="k">Ký hiệu / Số HĐĐT</span><span className="v mono">{xmlPanel.data.serialNo} · {xmlPanel.data.invoiceNo}</span></div>
                    <div className="dl-item"><span className="k">Mã tra cứu Hilo</span><span className="v mono">{xmlPanel.data.lookupCode}</span></div>
                    <div className="dl-item"><span className="k">Tổng thanh toán</span><span className="v tnum"><b>{fmtMoney(xmlPanel.data.amount)}</b></span></div>
                    <div className="dl-item"><span className="k">Bằng chữ (&lt;TgTTTBChu&gt;)</span><span className="v">{xmlPanel.data.amountInWords}</span></div>
                  </div>
                  <div className="section-h">Kiểm định 12 tiêu chí TT78/2021 &amp; XAdES-BES</div>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: 8, marginBottom: 12 }}>
                    {(xmlPanel.data.checks || []).map(c => (
                      <div key={c.code} style={{ border: '1px solid var(--border)', borderRadius: 8, padding: '7px 10px', background: c.passed ? 'var(--ok-bg)' : 'var(--err-bg)', fontSize: 12 }}>
                        <div className="row" style={{ justifyContent: 'space-between' }}>
                          <b>{c.code}</b>
                          <Badge text={c.passed ? 'Đạt' : 'Lỗi'} css={c.passed ? 'success' : 'danger'} />
                        </div>
                        <div style={{ marginTop: 2 }}>{c.name}</div>
                        <div className="muted">{c.detail}</div>
                      </div>
                    ))}
                  </div>
                  <pre className="mono" style={{ background: '#0f172a', color: '#e2e8f0', padding: 12, borderRadius: 8, maxHeight: 220, overflow: 'auto', fontSize: 11.2, lineHeight: 1.45, margin: 0 }}>
                    {xmlPanel.data.xmlContent}
                  </pre>
                </>
              )}
            </div>
          )}
        </div>
      )}

      {/* TAB 4: SĐBS (ENDORSEMENTS) & TÁI TỤC */}
      {activeTab === 'endorsements' && (
        <div className="ws-grid-main-side">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Lập Phụ lục Sửa đổi Bổ sung (Endorsement / SĐBS)</h3>
                <span className="muted">Tính phí chênh lệch pro-rata tự động</span>
              </div>
              <div className="form-grid">
                <div>
                  <label>Loại sửa đổi *</label>
                  <select value={endorseForm.endorsementType} onChange={e => setEndorseForm(s => ({ ...s, endorsementType: e.target.value }))}>
                    {ENDORSEMENT_TYPES.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
                  </select>
                </div>
                <div>
                  <label>Ngày hiệu lực SĐBS</label>
                  <input type="date" value={endorseForm.effectiveDate} onChange={e => setEndorseForm(s => ({ ...s, effectiveDate: e.target.value }))} />
                </div>
                {endorseForm.endorsementType === 'PlateNumberUpdate' && (
                  <div><label>Biển số xe mới *</label><input value={endorseForm.newPlate} onChange={e => setEndorseForm(s => ({ ...s, newPlate: e.target.value }))} placeholder="30K-999.88" /></div>
                )}
                {endorseForm.endorsementType === 'OwnershipTransfer' && (
                  <div><label>Tên chủ xe mới *</label><input value={endorseForm.newCustomerName} onChange={e => setEndorseForm(s => ({ ...s, newCustomerName: e.target.value }))} placeholder="Nguyễn Văn B" /></div>
                )}
                {endorseForm.endorsementType === 'SumInsuredOrRiderChange' && (
                  <div><label>Số tiền bảo hiểm mới (₫) *</label><input type="number" value={endorseForm.newSumInsured} onChange={e => setEndorseForm(s => ({ ...s, newSumInsured: e.target.value }))} placeholder={String(p.sumInsured)} /></div>
                )}
                {endorseForm.endorsementType === 'LienholderUpdate' && (
                  <div><label>Ngân hàng thụ hưởng mới *</label><input value={endorseForm.newLienholderBank} onChange={e => setEndorseForm(s => ({ ...s, newLienholderBank: e.target.value }))} placeholder="VD: Vietcombank" /></div>
                )}
                <div style={{ gridColumn: '1 / -1' }}>
                  <label>Lý do / Ghi chú phụ lục</label>
                  <input value={endorseForm.note} onChange={e => setEndorseForm(s => ({ ...s, note: e.target.value }))} placeholder="VD: Xe mới ra biển số chính thức theo đăng ký..." />
                </div>
              </div>
              <div style={{ marginTop: 12 }}>
                <button type="button" className="btn sm" onClick={handleCreateEndorsement}>+ Tạo Phụ lục SĐBS</button>
              </div>
            </div>

            <div className="card" style={{ padding: 0, marginBottom: 0 }}>
              <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
                <h3 className="card-title">Lịch sử Phụ lục SĐBS ({endorsements.length})</h3>
              </div>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table data-no-row-detail="true">
                  <thead>
                    <tr>
                      <th>Mã SĐBS</th>
                      <th>Loại sửa đổi</th>
                      <th>Trước → Sau</th>
                      <th className="right">Phí chênh</th>
                      <th>Trạng thái</th>
                      <th>Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {endorsements.map(e => (
                      <tr key={e.id}>
                        <td className="mono"><b>{e.code}</b><div className="muted">{fmtDate(e.effectiveDate)}</div></td>
                        <td>{e.endorsementType}</td>
                        <td>
                          <div className="muted">{e.beforeSummary}</div>
                          <div><b>→ {e.afterSummary}</b></div>
                        </td>
                        <td className="right tnum"><b>{fmtMoney(e.deltaPremium)}</b></td>
                        <td><Badge text={e.status} css={e.status === 'Issued' || e.status === 'Approved' ? 'success' : e.status === 'Rejected' ? 'danger' : 'warning'} /></td>
                        <td>
                          <div className="row" style={{ gap: 4, flexWrap: 'nowrap' }}>
                            <button type="button" className="btn ghost xs" onClick={() => api.previewEndorsementPdf(e.id, e.code).catch(ex => flash(false, ex.message))}>In (.pdf)</button>
                            {e.status === 'PendingUW' && (
                              <>
                                <button type="button" className="btn success xs" onClick={() => act(() => api.approveEndorsement(e.id, { approve: true, by: 'Thẩm định viên (UW)' }))}>Duyệt</button>
                                <button type="button" className="btn danger xs" onClick={() => act(() => api.approveEndorsement(e.id, { approve: false, by: 'Thẩm định viên (UW)' }))}>Từ chối</button>
                              </>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                    {endorsements.length === 0 && (
                      <tr><td colSpan={6} className="muted">Chưa có phụ lục SĐBS nào phát sinh trên hợp đồng này.</td></tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Quản lý Tái tục (Renewal T-30 / T-60)</h3>
              <Badge text={p.expiringSoon ? `Còn ${p.daysToExpiry}N` : p.statusText} css={p.expiringSoon ? 'warning' : p.statusCss} />
            </div>
            <div className="dl">
              <div className="dl-item"><span className="k">Ngày hết hạn</span><span className="v">{fmtDate(p.endDate)}</span></div>
              <div className="dl-item"><span className="k">Số lần CSKH liên hệ</span><span className="v">{p.renewalContactCount || 0} lần</span></div>
              <div className="dl-item"><span className="k">Lần liên hệ gần nhất</span><span className="v">{fmtDate(p.lastRenewalContactAt)}</span></div>
              <div className="dl-item"><span className="k">Kết quả gần nhất</span><span className="v">{p.renewalOutcome || 'Chưa ghi nhận'}</span></div>
            </div>

            <div className="section-h">Ghi nhận Chăm sóc / Liên hệ Tái tục</div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              <select value={renewalOutcome} onChange={e => setRenewalOutcome(e.target.value)}>
                <option value="Quan tâm tái tục">Quan tâm tái tục</option>
                <option value="Đã gửi báo giá NCB">Đã gửi báo giá NCB</option>
                <option value="Hẹn gọi lại">Hẹn gọi lại</option>
                <option value="Không tái tục">Không tái tục</option>
              </select>
              <input value={renewalContactNote} onChange={e => setRenewalContactNote(e.target.value)} placeholder="Nội dung trao đổi với chủ xe..." />
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => act(async () => {
                  const r = await api.logRenewalContact(p.id, { note: renewalContactNote || 'Đã liên hệ nhắc lịch tái tục', outcome: renewalOutcome })
                  setRenewalContactNote('')
                  return r
                }, 'Đã ghi nhận lịch sử liên hệ tái tục.')}
              >
                Lưu lịch sử liên hệ
              </button>
            </div>

            <div className="section-h">Phát hành Hợp đồng Tái tục năm mới</div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              <input value={renewNote} onChange={e => setRenewNote(e.target.value)} placeholder="Ghi chú đơn tái tục..." />
              <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" checked={renewAutoUw} onChange={e => setRenewAutoUw(e.target.checked)} />
                <span>Tự duyệt Thẩm định (Auto-UW) nếu xe không tổn thất</span>
              </label>
              <button type="button" className="btn sm" disabled={p.status === 3} onClick={handleRenewNow}>
                ↻ Tái tục Hợp đồng năm mới
              </button>
            </div>
          </div>
        </div>
      )}

      {/* TAB 5: HỒ SƠ BỒI THƯỜNG (CLAIMS) */}
      {activeTab === 'claims' && (
        <div className="ws-page">
          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">Hồ sơ Bồi thường thuộc Hợp đồng {p.code} ({p.claims.length})</h3>
              <button type="button" className="btn sm" onClick={() => nav(`/claims/new?policyId=${p.id}`)}>
                + Mở Form Khai báo FNOL Full-Page
              </button>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Mã BT</th>
                    <th>Ngày sự cố</th>
                    <th>Nội dung tổn thất</th>
                    <th>GĐV / Gara</th>
                    <th className="right">Yêu cầu BT</th>
                    <th className="right">Duyệt ròng</th>
                    <th>Trạng thái</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {p.claims.map(c => (
                    <tr
                      key={c.id}
                      className="clickable"
                      onClick={() => nav(`/claims/${c.id}`)}
                      onDoubleClick={() => nav(`/claims/${c.id}`)}
                    >
                      <td>
                        <button type="button" className="code-link" onClick={e => { e.stopPropagation(); nav(`/claims/${c.id}`) }}>
                          {c.code}
                        </button>
                      </td>
                      <td>{fmtDate(c.incidentDate)}</td>
                      <td style={{ maxWidth: 280 }}>{c.description}</td>
                      <td>
                        <div>{c.surveyorName || '—'}</div>
                        <div className="muted">{c.garageName || '—'}</div>
                      </td>
                      <td className="right tnum">{fmtMoney(c.claimAmount)}</td>
                      <td className="right tnum"><b>{(c.netApprovedAmount ?? c.assessedAmount) != null ? fmtMoney(c.netApprovedAmount ?? c.assessedAmount) : '—'}</b></td>
                      <td><Badge text={c.statusText} css={c.statusCss} /></td>
                      <td onClick={e => e.stopPropagation()}>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/claims/${c.id}`)}>
                          Mở hồ sơ →
                        </button>
                      </td>
                    </tr>
                  ))}
                  {p.claims.length === 0 && (
                    <tr><td colSpan={8} className="muted">Hợp đồng chưa phát sinh yêu cầu bồi thường nào (NCB tốt).</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {p.status === 1 && (
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h3 className="card-title">Khai báo Tổn thất nhanh (FNOL) ngay trên Hợp đồng</h3>
                <span className="muted">Tự động chuyển sang Không gian xử lý Bồi thường 5 bước</span>
              </div>
              <div className="form-grid">
                <div><label>Ngày xảy ra sự cố *</label><input type="date" value={fnolForm.incidentDate} onChange={e => setFnolForm(s => ({ ...s, incidentDate: e.target.value }))} /></div>
                <div><label>Gara / Xưởng tiếp nhận</label><input value={fnolForm.garageName} onChange={e => setFnolForm(s => ({ ...s, garageName: e.target.value }))} placeholder="VD: MiniService Cầu Giấy" /></div>
                <div><label>Số tiền yêu cầu dự kiến (₫) *</label><input type="number" value={fnolForm.claimAmount} onChange={e => setFnolForm(s => ({ ...s, claimAmount: e.target.value }))} placeholder="15000000" /></div>
                <div style={{ gridColumn: '1 / -1' }}>
                  <label>Mô tả diễn biến &amp; vị trí tổn thất *</label>
                  <input value={fnolForm.description} onChange={e => setFnolForm(s => ({ ...s, description: e.target.value }))} placeholder="VD: Va chạm cản trước bên phải và cụm đèn LED tại ngã tư..." />
                </div>
              </div>
              <div style={{ marginTop: 12 }}>
                <button type="button" className="btn warning sm" onClick={handleFileFnol}>+ Tiếp nhận FNOL &amp; Mở Hồ sơ Bồi thường</button>
              </div>
            </div>
          )}
        </div>
      )}

      {/* TAB 6: HOA HỒNG TT67 & NHẬT KÝ AUDIT */}
      {activeTab === 'commission' && (
        <div className="ws-page">
          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">Sổ cái Hoa hồng Đại lý (Tuân thủ trần TT67/2023 &lt;= 20%)</h3>
              <button type="button" className="btn ghost sm" onClick={() => act(() => api.syncCommissions(), 'Đã đồng bộ hoa hồng TT67.')}>
                ↻ Đồng bộ Hoa hồng TT67
              </button>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Mã bút toán</th>
                    <th>Hãng BH</th>
                    <th className="right">Phí thuần tính HH</th>
                    <th className="right">Hoa hồng gộp</th>
                    <th className="right">Chi TVV (40%)</th>
                    <th className="right">Thu hồi Clawback</th>
                    <th className="right">Biên ròng</th>
                    <th>Trạng thái</th>
                    <th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {commissions.map(c => (
                    <tr key={c.id}>
                      <td className="mono"><b>{c.code}</b></td>
                      <td>{c.insurerName || p.insurer}</td>
                      <td className="right tnum">{fmtMoney(c.netPremiumBase)}</td>
                      <td className="right tnum"><b>{fmtMoney(c.grossCommissionAmount)}</b></td>
                      <td className="right tnum">{fmtMoney(c.agentShareAmount)}</td>
                      <td className="right tnum" style={{ color: c.clawbackAmount > 0 ? 'var(--err)' : undefined }}>{fmtMoney(c.clawbackAmount)}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)' }}><b>{fmtMoney(c.netMargin)}</b></td>
                      <td><Badge text={c.status} css={c.status === 'Settled' ? 'success' : c.status === 'ClawedBack' ? 'danger' : 'info'} /></td>
                      <td>
                        {(c.status === 'Accrued' || c.status === 'Payable') && (
                          <button type="button" className="btn success xs" onClick={() => act(() => api.settleCommission(c.id))}>Quyết toán</button>
                        )}
                      </td>
                    </tr>
                  ))}
                  {commissions.length === 0 && (
                    <tr><td colSpan={9} className="muted">Chưa có bút toán hoa hồng cho hợp đồng này (nhấn "Đồng bộ Hoa hồng TT67" sau khi thu phí).</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">Nhật ký Kiểm toán (Audit Log bất biến)</h3>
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
                    <th>Nội dung chi tiết</th>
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
                    <tr><td colSpan={5} className="muted">Chưa có nhật ký kiểm toán riêng cho hợp đồng {p.code}. Bật hộp kiểm phía trên để xem nhật ký toàn tổ chức.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}
    </div>
  )
}
