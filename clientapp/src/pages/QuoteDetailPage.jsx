import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom'
import { api, fmtMoney, TYPES } from '../api'
import { Icon } from '../components/EnterprisePrimitives'
import { Badge, Flash } from '../components/UiShared'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const QUOTE_STORAGE_KEY = 'miniins_quote_detail_ctx'

const DEFAULT_PARAMS = {
  type: 1,
  vehicleCategory: 'SedanUnder6',
  usageType: 'NonCommercial',
  vehicleYear: new Date().getFullYear(),
  seatCount: 5,
  sumInsured: 850000000,
  termMonths: 12,
  deductibleAmount: 500000,
  ncbLevel: 0,
  flood: true,
  theft: false,
  genuineGarage: true
}

const CATEGORY_LABELS = {
  SedanUnder6: 'Sedan / CUV <= 6 chỗ',
  SuvMpv6To11: 'SUV / MPV 7–11 chỗ',
  ElectricVehicle: 'Xe điện EV (IONIQ 5 / Pin)',
  Pickup: 'Pickup / Bán tải'
}

const USAGE_LABELS = {
  NonCommercial: 'Gia đình / Không KDVT',
  RideHailingTaxi: 'Kinh doanh vận tải / Taxi',
  CommercialCargo: 'Vận tải hàng hóa'
}

function readStoredParams(locationState) {
  if (locationState?.params) {
    return { ...DEFAULT_PARAMS, ...locationState.params }
  }
  try {
    const raw = sessionStorage.getItem(QUOTE_STORAGE_KEY)
    if (raw) {
      const parsed = JSON.parse(raw)
      if (parsed?.params) return { ...DEFAULT_PARAMS, ...parsed.params }
    }
  } catch { /* ignore */ }
  return { ...DEFAULT_PARAMS }
}

function persistQuoteParams(params) {
  try {
    sessionStorage.setItem(QUOTE_STORAGE_KEY, JSON.stringify({ params }))
  } catch { /* ignore */ }
}

export function QuoteDetailPage({ notify }) {
  const { id } = useParams()
  const nav = useNavigate()
  const loc = useLocation()

  const [params, setParams] = useState(() => readStoredParams(loc.state))
  const [matrix, setMatrix] = useState(() => Array.isArray(loc.state?.matrix) ? loc.state.matrix : [])
  const [tndsBaseline, setTndsBaseline] = useState(null)
  const [physicalBaseline, setPhysicalBaseline] = useState(null)
  const [customers, setCustomers] = useState([])
  const [vehicles, setVehicles] = useState([])
  const [riders, setRiders] = useState([])
  const [banks, setBanks] = useState([])
  const [loading, setLoading] = useState(true)
  const [recalcBusy, setRecalcBusy] = useState(false)
  const [convertBusy, setConvertBusy] = useState(false)
  const [loadErr, setLoadErr] = useState('')
  const [msg, setMsg] = useState(null)
  const [createdPolicy, setCreatedPolicy] = useState(null)

  const [selectedCustomerId, setSelectedCustomerId] = useState('')
  const [selectedVehicleId, setSelectedVehicleId] = useState('')
  const [cust, setCust] = useState({
    customerName: '',
    customerPhone: '',
    identityOrTaxNo: '',
    address: '',
    kycStatus: 'Chưa gắn Master KYC',
    vehiclePlate: '',
    vinNumber: '',
    engineNumber: '',
    vehicleModel: 'Hyundai Tucson 2.0',
    lienholderBank: '',
    autoUw: false,
    note: ''
  })

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    notify?.(ok, text)
    setTimeout(() => setMsg(prev => (prev && prev.text === text ? null : prev)), 5000)
  }, [notify])

  const buildReqPayload = useCallback((p) => ({
    type: Number(p.type),
    vehicleCategory: p.vehicleCategory,
    usageType: p.usageType,
    vehicleYear: Number(p.vehicleYear),
    seatCount: Number(p.seatCount),
    sumInsured: Number(p.sumInsured),
    termMonths: Number(p.termMonths || 12),
    deductibleAmount: Number(p.deductibleAmount),
    ncbLevel: Number(p.ncbLevel),
    flood: Boolean(p.flood),
    theft: Boolean(p.theft),
    genuineGarage: Boolean(p.genuineGarage)
  }), [])

  const fetchMatrixAndBreakdowns = useCallback(async (nextParams, silent = false) => {
    if (!silent) setRecalcBusy(true)
    setLoadErr('')
    const reqBody = buildReqPayload(nextParams)
    persistQuoteParams(reqBody)
    const isCommercial = reqBody.usageType !== 'NonCommercial'
    try {
      const [matRes, tndsRes, physRes] = await Promise.all([
        api.quoteMatrix(reqBody),
        api.calcPremium({
          type: 0,
          sumInsured: reqBody.sumInsured,
          vehicleYear: reqBody.vehicleYear,
          termMonths: reqBody.termMonths,
          seatCount: reqBody.seatCount,
          isCommercial,
          deductible: reqBody.deductibleAmount,
          ncbLevel: reqBody.ncbLevel,
          flood: false,
          theft: false,
          genuineGarage: false
        }),
        api.calcPremium({
          type: 1,
          sumInsured: reqBody.sumInsured,
          vehicleYear: reqBody.vehicleYear,
          termMonths: reqBody.termMonths,
          seatCount: reqBody.seatCount,
          isCommercial,
          deductible: reqBody.deductibleAmount,
          ncbLevel: reqBody.ncbLevel,
          flood: reqBody.flood,
          theft: reqBody.theft,
          genuineGarage: reqBody.genuineGarage
        })
      ])
      setMatrix(Array.isArray(matRes.data) ? matRes.data : [])
      setTndsBaseline(tndsRes.data || null)
      setPhysicalBaseline(physRes.data || null)
    } catch (e) {
      setLoadErr(e.message || 'Không tải được dữ liệu báo giá đa hãng.')
    } finally {
      setLoading(false)
      setRecalcBusy(false)
    }
  }, [buildReqPayload])

  useEffect(() => {
    window.scrollTo(0, 0)
    fetchMatrixAndBreakdowns(params, true)
    Promise.allSettled([
      api.masterList('customers', { page: 1, pageSize: 100 }),
      api.masterList('vehicles', { page: 1, pageSize: 100 }),
      api.masterList('riders', { page: 1, pageSize: 50 }),
      api.masterList('banks', { page: 1, pageSize: 50 })
    ]).then(([cR, vR, rR, bR]) => {
      if (cR.status === 'fulfilled') setCustomers(cR.value.data?.items || [])
      if (vR.status === 'fulfilled') setVehicles(vR.value.data?.items || [])
      if (rR.status === 'fulfilled') setRiders(rR.value.data?.items || [])
      if (bR.status === 'fulfilled') setBanks(bR.value.data?.items || [])
    })
  }, [id])

  const selectedQuote = useMemo(() => {
    if (!matrix.length) return null
    return matrix.find(r => String(r.insurerId) === String(id)) || matrix[0]
  }, [matrix, id])

  const lowestQuote = useMemo(() => {
    if (!matrix.length) return null
    return [...matrix].sort((a, b) => Number(a.totalPayable || 0) - Number(b.totalPayable || 0))[0]
  }, [matrix])

  const selectedVehicleObj = useMemo(
    () => vehicles.find(v => String(v.id) === String(selectedVehicleId)) || null,
    [vehicles, selectedVehicleId]
  )

  const selectedCustomerObj = useMemo(
    () => customers.find(c => String(c.id) === String(selectedCustomerId)) || null,
    [customers, selectedCustomerId]
  )

  const exportQuoteExcel = useCallback(() => {
    const title = selectedQuote
      ? `Chi tiết Báo giá ${selectedQuote.insurerCode} — ${selectedQuote.insurerName}`
      : 'Chi tiết Báo giá Đa hãng'
    return api.exportCurrentTable(
      'xlsx',
      title,
      ['Mã hãng', 'Hãng Bảo hiểm', 'Tỷ lệ %', 'STBH (VNĐ)', 'Phí chưa VAT', 'Phí ĐKBS', 'VAT (10%)', 'Quỹ 1%', 'Hoa hồng (%)', 'Tổng thanh toán'],
      matrix.map(r => [
        r.insurerCode,
        r.insurerName,
        Number(r.effectiveRatePct || 0),
        Number(r.sumInsured || 0),
        Number(r.netPremium || 0),
        Number(r.ridersFee || 0),
        Number(r.vatAmount || 0),
        Number(r.motorFundAmount || 0),
        Number(r.commissionRatePct || 0),
        Number(r.totalPayable || 0)
      ]),
      `BaoGia_${selectedQuote?.insurerCode || id}`
    )
  }, [selectedQuote, matrix, id])

  const exportQuotePdf = useCallback(() => {
    const title = selectedQuote
      ? `CHI TIẾT BÁO GIÁ ĐA HÃNG — ${selectedQuote.insurerCode} (${selectedQuote.insurerName})`
      : 'CHI TIẾT BÁO GIÁ ĐA HÃNG'
    return api.exportCurrentTable(
      'pdf',
      title,
      ['Hãng BH', 'Tỷ lệ %', 'Phí thuần', 'ĐKBS', 'VAT 10%', 'Quỹ 1%', 'Tổng thanh toán'],
      matrix.map(r => [
        `${r.insurerCode} - ${r.insurerName}`,
        `${r.effectiveRatePct}%`,
        fmtMoney(r.netPremium),
        fmtMoney(r.ridersFee),
        fmtMoney(r.vatAmount),
        fmtMoney(r.motorFundAmount),
        fmtMoney(r.totalPayable)
      ])
    )
  }, [selectedQuote, matrix])

  useVinaPageExport({
    screenKey: `ins-quote-${id}`,
    title: selectedQuote ? `Báo giá ${selectedQuote.insurerCode} — ${selectedQuote.insurerName}` : `Chi tiết Báo giá #${id}`,
    onExportExcel: exportQuoteExcel,
    onExportPdf: exportQuotePdf
  }, [id, selectedQuote, exportQuoteExcel, exportQuotePdf])

  const pickCustomer = (cid) => {
    setSelectedCustomerId(cid)
    const c = customers.find(x => String(x.id) === String(cid))
    if (!c) return
    setCust(s => ({
      ...s,
      customerName: c.fullName || s.customerName,
      customerPhone: c.phone || s.customerPhone,
      identityOrTaxNo: c.identityOrTaxNo || '',
      address: [c.address, c.provinceCity].filter(Boolean).join(', '),
      kycStatus: c.kycStatus || 'Verified'
    }))
  }

  const pickVehicle = (vid) => {
    setSelectedVehicleId(vid)
    const v = vehicles.find(x => String(x.id) === String(vid))
    if (!v) return
    const nextParams = {
      ...params,
      vehicleCategory: v.vehicleCategory || params.vehicleCategory,
      usageType: v.usageType || params.usageType,
      vehicleYear: v.manufactureYear || params.vehicleYear,
      seatCount: v.seatCount || params.seatCount,
      sumInsured: v.estimatedMarketValue > 0 ? v.estimatedMarketValue : params.sumInsured,
      ncbLevel: v.currentNcbLevel ?? params.ncbLevel
    }
    setParams(nextParams)
    setCust(s => ({
      ...s,
      vehiclePlate: v.plateNumber || s.vehiclePlate,
      vinNumber: v.vinNumber || '',
      engineNumber: v.engineNumber || '',
      vehicleModel: [v.brand, v.model].filter(Boolean).join(' ') || s.vehicleModel
    }))
    fetchMatrixAndBreakdowns(nextParams)
  }

  const handleConvert = async (e) => {
    e?.preventDefault()
    if (!selectedQuote) return
    if (!cust.customerName.trim() || !cust.vehiclePlate.trim()) {
      return flash(false, 'Vui lòng nhập đầy đủ Tên chủ xe và Biển số xe trước khi chốt cấp đơn.')
    }
    setConvertBusy(true)
    try {
      const r = await api.convertQuote({
        insurerId: selectedQuote.insurerId,
        type: Number(params.type),
        sumInsured: Number(selectedQuote.sumInsured),
        premium: Number(selectedQuote.totalPayable),
        vehicleYear: Number(params.vehicleYear),
        seatCount: Number(params.seatCount),
        isCommercialUse: params.usageType !== 'NonCommercial',
        deductibleAmount: Number(params.deductibleAmount),
        ncbLevel: Number(params.ncbLevel),
        includesFloodClause: Boolean(params.flood),
        includesTheftClause: Boolean(params.theft),
        includesGenuineGarage: Boolean(params.genuineGarage),
        customerName: cust.customerName.trim(),
        customerPhone: cust.customerPhone?.trim() || null,
        vehiclePlate: cust.vehiclePlate.trim(),
        vehicleModel: cust.vehicleModel?.trim() || null,
        lienholderBank: cust.lienholderBank?.trim() || null,
        autoUw: Boolean(cust.autoUw && Number(params.type) === 0),
        note: cust.note?.trim() || `Chuyển đổi từ Báo giá ${selectedQuote.insurerCode} (${TYPES[Number(params.type)] || 'Motor'})`
      })
      setCreatedPolicy({ id: r.data?.policyId, code: r.data?.code })
      flash(true, r.data?.msg || 'Đã chuyển báo giá thành hợp đồng bảo hiểm.')
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setConvertBusy(false)
    }
  }

  if (loading && !selectedQuote) {
    return (
      <div className="ws-page" data-no-row-detail="true">
        <div className="card"><span className="muted">Đang tải không gian Chi tiết Báo giá #{id}...</span></div>
      </div>
    )
  }

  if (loadErr && !selectedQuote) {
    return (
      <div className="ws-page" data-no-row-detail="true">
        <div className="card">
          <Flash msg={{ ok: false, text: loadErr }} />
          <button type="button" className="btn ghost sm" onClick={() => nav('/quotes')}>← Quay lại Báo giá Đa hãng</button>
        </div>
      </div>
    )
  }

  const estCommissionAmt = selectedQuote
    ? Math.round(Number(selectedQuote.netPremium || 0) * (Number(selectedQuote.commissionRatePct || 0) / 100))
    : 0
  const activeRiderNames = [
    params.flood && 'Thủy kích (+0.10%)',
    params.theft && 'Mất cắp bộ phận (+0.10%)',
    params.genuineGarage && 'Sửa chữa chính hãng MiniService (+0.10%)'
  ].filter(Boolean)
  const combinedPackageTotal = Number(tndsBaseline?.premium || 0) + Number(selectedQuote?.totalPayable || 0)

  return (
    <div className="ws-page" data-no-row-detail="true">
      {/* HEADER */}
      <div className="ws-header">
        <div className="ws-breadcrumb-row">
          <div className="ws-breadcrumb">
            <Link to="/">MiniInsurance</Link>
            <span>/</span>
            <Link to="/quotes">Báo giá Đa hãng</Link>
            <span>/</span>
            <strong className="mono">{selectedQuote ? `BG-${selectedQuote.insurerCode}` : `#${id}`}</strong>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => nav('/quotes')}>
              ← Quay lại Báo giá Đa hãng
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav('/policies')}>
              Danh sách Hợp đồng →
            </button>
          </div>
        </div>

        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span className="mono">BG-{selectedQuote?.insurerCode || id}</span>
              <span>— {selectedQuote?.insurerName || 'Báo giá Bảo hiểm'}</span>
              <Badge text={TYPES[Number(params.type)] || 'Motor'} css="primary" />
              {selectedQuote?.isRecommended && <Badge text="Hãng mặc định" css="success" />}
              {lowestQuote && selectedQuote && selectedQuote.insurerId === lowestQuote.insurerId && (
                <Badge text="Giá tốt nhất" css="info" />
              )}
            </h1>
            <div className="ws-subtitle">
              <span>Phân nhóm: <b>{CATEGORY_LABELS[params.vehicleCategory] || params.vehicleCategory}</b></span>
              <span>· Mục đích: <b>{USAGE_LABELS[params.usageType] || params.usageType}</b></span>
              <span>· Năm SX: <b>{params.vehicleYear}</b> ({params.seatCount} chỗ)</span>
              <span>· Thời hạn: <b>{params.termMonths || 12} tháng</b></span>
            </div>
          </div>

          <div className="ws-actions">
            <button type="button" className="btn ghost sm" onClick={() => exportQuoteExcel().catch(e => flash(false, e.message))}>
              <Icon name="fileCheck" size={14} /><span>Xuất Excel (.xlsx)</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => exportQuotePdf().catch(e => flash(false, e.message))}>
              <Icon name="printer" size={14} /><span>Xuất PDF (.pdf)</span>
            </button>
            <button type="button" className="btn sm" disabled={recalcBusy} onClick={() => fetchMatrixAndBreakdowns(params)}>
              {recalcBusy ? 'Đang tính lại...' : 'Tính lại Đa hãng'}
            </button>
          </div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {createdPolicy?.id && (
        <div className="ws-inline-panel ok">
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <div>
              <strong>✓ Đã chuyển Báo giá thành Hợp đồng {createdPolicy.code}</strong>
              <div className="muted">Hợp đồng đã được khởi tạo trong hệ thống và sẵn sàng thẩm định UW / thu phí.</div>
            </div>
            <button type="button" className="btn sm" onClick={() => nav(`/policies/${createdPolicy.id}`)}>
              Mở Hợp đồng {createdPolicy.code} →
            </button>
          </div>
        </div>
      )}

      {/* 4 KPI CARDS */}
      <div className="ws-kpi-4">
        <div className="ws-kpi-card">
          <span className="k-label">Tổng phí thanh toán ({selectedQuote?.insurerCode})</span>
          <span className="k-val" style={{ color: 'var(--brand)' }}>{fmtMoney(selectedQuote?.totalPayable)}</span>
          <span className="k-sub">Tỷ lệ hiệu dụng: {selectedQuote?.effectiveRatePct ?? 0}% · VAT 10%: {fmtMoney(selectedQuote?.vatAmount)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Số tiền bảo hiểm (STBH)</span>
          <span className="k-val">{fmtMoney(selectedQuote?.sumInsured ?? params.sumInsured)}</span>
          <span className="k-sub">Khấu trừ: {fmtMoney(selectedQuote?.deductibleAmount ?? params.deductibleAmount)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Phí ĐKBS &amp; Điều chỉnh NCB</span>
          <span className="k-val" style={{ color: 'var(--info)' }}>{fmtMoney(selectedQuote?.ridersFee ?? 0)}</span>
          <span className="k-sub">NCB: {Number(selectedQuote?.ncbDiscountPct || 0) > 0 ? `+${selectedQuote.ncbDiscountPct}%` : `${selectedQuote?.ncbDiscountPct || 0}%`} · {activeRiderNames.length} ĐKBS</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Hoa hồng TT67 ước tính</span>
          <span className="k-val" style={{ color: 'var(--ok)' }}>{fmtMoney(estCommissionAmt)}</span>
          <span className="k-sub">Biểu hoa hồng hãng: {selectedQuote?.commissionRatePct ?? 0}% (trần TT67 ≤ 20%)</span>
        </div>
      </div>

      {/* MAIN + SIDE WORKSPACE */}
      <div className="ws-grid-main-side">
        {/* LEFT COLUMN */}
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
          {/* 1. CUSTOMER KYC & VEHICLE VIN / SPECS */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">1. Hồ sơ Chủ xe (KYC) &amp; Thông số Phương tiện (VIN)</h3>
              <span className="muted">Chọn từ Master KYC / Xe hoặc nhập trực tiếp để cấp đơn</span>
            </div>
            <div className="form-grid" style={{ marginBottom: 12 }}>
              <div>
                <label>Chọn nhanh Chủ xe (Master KYC)</label>
                <select value={selectedCustomerId} onChange={e => pickCustomer(e.target.value)}>
                  <option value="">-- Nhập tay hoặc chọn khách hàng KYC --</option>
                  {customers.map(c => (
                    <option key={c.id} value={c.id}>{c.customerCode} · {c.fullName} ({c.phone || c.identityOrTaxNo})</option>
                  ))}
                </select>
              </div>
              <div>
                <label>Chọn nhanh Phương tiện &amp; VIN (Master Xe)</label>
                <select value={selectedVehicleId} onChange={e => pickVehicle(e.target.value)}>
                  <option value="">-- Nhập tay hoặc chọn phương tiện VIN --</option>
                  {vehicles.map(v => (
                    <option key={v.id} value={v.id}>
                      {v.plateNumber} · {v.brand} {v.model} ({v.manufactureYear}){v.isBlacklisted ? ' [BLACKLIST]' : ''}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            {selectedVehicleObj?.isBlacklisted && (
              <div className="ws-inline-panel danger" style={{ marginBottom: 12, padding: '10px 12px' }}>
                <strong>Cảnh báo Blacklist phương tiện:</strong> {selectedVehicleObj.blacklistReason || 'Xe thuộc danh sách rủi ro cao, cần thẩm định UW chuyên sâu.'}
              </div>
            )}

            <div className="dl">
              <div className="dl-item"><span className="k">Trạng thái KYC</span><span className="v">{selectedCustomerObj ? `${selectedCustomerObj.kycStatus} (${selectedCustomerObj.customerTier})` : cust.kycStatus}</span></div>
              <div className="dl-item"><span className="k">CCCD / MST</span><span className="v mono">{cust.identityOrTaxNo || '—'}</span></div>
              <div className="dl-item"><span className="k">Số khung VIN</span><span className="v mono">{cust.vinNumber || '—'}</span></div>
              <div className="dl-item"><span className="k">Số máy (Engine)</span><span className="v mono">{cust.engineNumber || '—'}</span></div>
            </div>

            <div className="form-grid">
              <div><label>Tên khách hàng / Chủ xe *</label><input value={cust.customerName} onChange={e => setCust({ ...cust, customerName: e.target.value })} placeholder="VD: Nguyễn Văn An" /></div>
              <div><label>Số điện thoại</label><input value={cust.customerPhone} onChange={e => setCust({ ...cust, customerPhone: e.target.value })} placeholder="090..." /></div>
              <div><label>Biển số xe *</label><input value={cust.vehiclePlate} onChange={e => setCust({ ...cust, vehiclePlate: e.target.value })} placeholder="30K-888.66" /></div>
              <div><label>Mẫu xe / Dòng xe</label><input value={cust.vehicleModel} onChange={e => setCust({ ...cust, vehicleModel: e.target.value })} /></div>
              <div>
                <label>Chọn nhanh Ngân hàng Thụ hưởng</label>
                <select value={banks.some(b => b.bankName === cust.lienholderBank) ? cust.lienholderBank : ''} onChange={e => setCust({ ...cust, lienholderBank: e.target.value })}>
                  <option value="">-- Không vay / Tự nhập --</option>
                  {banks.map(b => <option key={b.id} value={b.bankName}>{b.bankCode} · {b.bankName}</option>)}
                </select>
              </div>
              <div><label>Ngân hàng Thụ hưởng (Lienholder)</label><input value={cust.lienholderBank} onChange={e => setCust({ ...cust, lienholderBank: e.target.value })} placeholder="BIDV / Vietcombank..." /></div>
            </div>
          </div>

          {/* 2. QUOTE PARAMETERS & ĐKBS RIDERS */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">2. Tham số Định phí NĐ 67/2023 &amp; Điều khoản Bổ sung (ĐKBS)</h3>
              <button type="button" className="btn ghost sm" disabled={recalcBusy} onClick={() => fetchMatrixAndBreakdowns(params)}>
                {recalcBusy ? 'Đang cập nhật...' : 'Áp dụng & Tính lại'}
              </button>
            </div>
            <div className="form-grid">
              <div>
                <label>Nghiệp vụ bảo hiểm</label>
                <select value={params.type} onChange={e => setParams({ ...params, type: Number(e.target.value) })}>
                  <option value={0}>TNDS bắt buộc (NĐ 67/2023)</option>
                  <option value={1}>Vật chất thân vỏ ô tô</option>
                  <option value={2}>Tai nạn người ngồi trên xe</option>
                </select>
              </div>
              <div>
                <label>Phân nhóm xe</label>
                <select value={params.vehicleCategory} onChange={e => setParams({ ...params, vehicleCategory: e.target.value })}>
                  <option value="SedanUnder6">Sedan / CUV &lt;= 6 chỗ</option>
                  <option value="SuvMpv6To11">SUV / MPV 7–11 chỗ</option>
                  <option value="ElectricVehicle">Xe điện EV (IONIQ 5 / Pin)</option>
                  <option value="Pickup">Pickup / Bán tải</option>
                </select>
              </div>
              <div>
                <label>Mục đích sử dụng</label>
                <select value={params.usageType} onChange={e => setParams({ ...params, usageType: e.target.value })}>
                  <option value="NonCommercial">Gia đình / Không KDVT</option>
                  <option value="RideHailingTaxi">Kinh doanh vận tải / Taxi</option>
                  <option value="CommercialCargo">Vận tải hàng hóa</option>
                </select>
              </div>
              <div><label>Năm sản xuất</label><input type="number" value={params.vehicleYear} onChange={e => setParams({ ...params, vehicleYear: e.target.value })} /></div>
              <div><label>Số chỗ ngồi</label><input type="number" min="2" max="45" value={params.seatCount} onChange={e => setParams({ ...params, seatCount: e.target.value })} /></div>
              <div><label>Giá trị xe / STBH (₫)</label><input type="number" value={params.sumInsured} onChange={e => setParams({ ...params, sumInsured: e.target.value })} /></div>
              <div>
                <label>Mức miễn thường (₫)</label>
                <select value={params.deductibleAmount} onChange={e => setParams({ ...params, deductibleAmount: Number(e.target.value) })}>
                  <option value={500000}>500.000 ₫ (Chuẩn)</option>
                  <option value={1000000}>1.000.000 ₫ (-5% phí)</option>
                  <option value={2000000}>2.000.000 ₫ (-10% phí)</option>
                </select>
              </div>
              <div>
                <label>Cấp NCB</label>
                <select value={params.ncbLevel} onChange={e => setParams({ ...params, ncbLevel: Number(e.target.value) })}>
                  <option value={3}>+3 năm không BT (-25%)</option>
                  <option value={2}>+2 năm không BT (-15%)</option>
                  <option value={1}>+1 năm không BT (-10%)</option>
                  <option value={0}>Chuẩn (0%)</option>
                  <option value={-1}>1-2 vụ BT (+15%)</option>
                  <option value={-2}>&gt;= 2 vụ BT (+30%)</option>
                </select>
              </div>
            </div>

            <div className="row" style={{ marginTop: 12 }}>
              <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" checked={Boolean(params.flood)} onChange={e => setParams({ ...params, flood: e.target.checked })} />
                <span>ĐKBS Thủy kích</span>
              </label>
              <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" checked={Boolean(params.theft)} onChange={e => setParams({ ...params, theft: e.target.checked })} />
                <span>ĐKBS Mất cắp bộ phận</span>
              </label>
              <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" checked={Boolean(params.genuineGarage)} onChange={e => setParams({ ...params, genuineGarage: e.target.checked })} />
                <span>ĐKBS Sửa chữa chính hãng MiniService</span>
              </label>
            </div>

            {riders.length > 0 && (
              <div className="ws-inline-panel" style={{ marginTop: 12, padding: '10px 12px', background: '#f8fafc' }}>
                <div style={{ fontWeight: 700, fontSize: 12, color: 'var(--text-secondary)', marginBottom: 4 }}>
                  Danh mục ĐKBS chuẩn áp dụng trên hệ thống ({riders.length} điều khoản)
                </div>
                <div className="muted">
                  {riders.map(r => `${r.code}: ${r.name}`).join(' · ')}
                </div>
              </div>
            )}
          </div>

          {/* 3. MULTI-INSURER COMPARISON MATRIX */}
          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">3. Bảng So sánh Báo giá Đa hãng ({matrix.length} hãng BH)</h3>
              <span className="muted">Bấm dòng để chuyển nhanh hãng đang xem chi tiết</span>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Hãng Bảo hiểm</th>
                    <th className="right">Tỷ lệ %</th>
                    <th className="right">Phí chưa VAT</th>
                    <th className="right">ĐKBS</th>
                    <th className="right">VAT (10%)</th>
                    <th className="right">Hoa hồng</th>
                    <th className="right">Tổng phí</th>
                    <th className="right">Chênh lệch</th>
                  </tr>
                </thead>
                <tbody>
                  {matrix.map(r => {
                    const isCurrent = selectedQuote && r.insurerId === selectedQuote.insurerId
                    const diff = lowestQuote ? Number(r.totalPayable || 0) - Number(lowestQuote.totalPayable || 0) : 0
                    return (
                      <tr
                        key={r.insurerId}
                        className="clickable"
                        style={isCurrent ? { background: 'var(--brand-soft)' } : undefined}
                        onClick={() => nav(`/quotes/${r.insurerId}`, { state: { params, matrix } })}
                      >
                        <td>
                          <button
                            type="button"
                            className="code-link"
                            onClick={e => { e.stopPropagation(); nav(`/quotes/${r.insurerId}`, { state: { params, matrix } }) }}
                          >
                            {r.insurerCode}
                          </button>
                          <span> — {r.insurerName}</span>
                          {isCurrent && <span style={{ marginLeft: 6 }}><Badge text="Đang chọn" css="primary" /></span>}
                        </td>
                        <td className="right tnum">{r.effectiveRatePct}%</td>
                        <td className="right tnum">{fmtMoney(r.netPremium)}</td>
                        <td className="right tnum">{fmtMoney(r.ridersFee)}</td>
                        <td className="right tnum">{fmtMoney(r.vatAmount)}</td>
                        <td className="right tnum">{r.commissionRatePct}%</td>
                        <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(r.totalPayable)}</b></td>
                        <td className="right tnum">
                          {diff <= 0 ? <Badge text="Thấp nhất" css="success" /> : <span className="muted">+{fmtMoney(diff)}</span>}
                        </td>
                      </tr>
                    )
                  })}
                  {matrix.length === 0 && (
                    <tr><td colSpan={8} className="muted">Chưa có bảng so sánh báo giá.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>

        {/* RIGHT STICKY BREAKDOWN + CONVERT ACTION */}
        <aside style={{ display: 'flex', flexDirection: 'column', gap: 14, position: 'sticky', top: 72 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Chi tiết Cấu phần Phí ({selectedQuote?.insurerCode})</h3>
              <Badge text={TYPES[Number(params.type)] || 'Motor'} css="primary" />
            </div>
            <div className="ws-breakdown">
              <div className="ws-breakdown-row">
                <span className="muted">TNDS bắt buộc NĐ 67/2023 (tham chiếu)</span>
                <strong className="tnum">{fmtMoney(tndsBaseline?.premium ?? 0)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Vật chất xe chuẩn (tham chiếu)</span>
                <strong className="tnum">{fmtMoney(physicalBaseline?.premium ?? 0)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Phí thuần trước VAT ({selectedQuote?.insurerCode})</span>
                <strong className="tnum">{fmtMoney(selectedQuote?.netPremium ?? 0)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Phụ phí ĐKBS ({activeRiderNames.length} điều khoản)</span>
                <strong className="tnum">{fmtMoney(selectedQuote?.ridersFee ?? 0)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Quỹ BH xe cơ giới (1% NĐ 67)</span>
                <strong className="tnum">{fmtMoney(selectedQuote?.motorFundAmount ?? 0)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Thuế GTGT (VAT 10%)</span>
                <strong className="tnum">{fmtMoney(selectedQuote?.vatAmount ?? 0)}</strong>
              </div>
              <div className="ws-breakdown-row total">
                <span>Tổng phí thanh toán</span>
                <span className="tnum">{fmtMoney(selectedQuote?.totalPayable ?? 0)}</span>
              </div>
            </div>

            {Number(params.type) === 1 && tndsBaseline?.premium > 0 && (
              <div className="ws-inline-panel" style={{ marginTop: 12, padding: '9px 12px', background: '#f8fafc' }}>
                <div className="muted">Combo dự kiến (Vật chất + TNDS NĐ67):</div>
                <div className="tnum" style={{ fontWeight: 800, fontSize: 14.5, color: 'var(--text)' }}>{fmtMoney(combinedPackageTotal)}</div>
              </div>
            )}

            {selectedQuote?.formulaNote && (
              <div className="ws-inline-panel ok" style={{ marginTop: 12, padding: '9px 12px', fontSize: 12 }}>
                <b>Ghi chú biểu phí:</b> {selectedQuote.formulaNote}
              </div>
            )}

            <form onSubmit={handleConvert} style={{ marginTop: 14, display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div>
                <label>Ghi chú chốt đơn</label>
                <input value={cust.note} onChange={e => setCust({ ...cust, note: e.target.value })} placeholder="VD: Khách đồng ý gói ĐKBS Thủy kích + Gara chính hãng" />
              </div>
              {Number(params.type) === 0 && (
                <label className="row" style={{ margin: 0, cursor: 'pointer', color: 'var(--brand)', fontWeight: 600 }}>
                  <input type="checkbox" checked={cust.autoUw} onChange={e => setCust({ ...cust, autoUw: e.target.checked })} />
                  <span>Bật Auto-UW TNDS bắt buộc NĐ 67</span>
                </label>
              )}
              <button type="submit" className="btn" disabled={convertBusy || !selectedQuote} style={{ width: '100%' }}>
                {convertBusy ? 'Đang tạo Hợp đồng...' : `Chốt cấp Hợp đồng (${selectedQuote?.insurerCode || ''}) →`}
              </button>
              <button type="button" className="btn ghost" onClick={() => nav('/quotes')} style={{ width: '100%' }}>
                ← Quay lại So sánh Báo giá
              </button>
            </form>
          </div>
        </aside>
      </div>
    </div>
  )
}
