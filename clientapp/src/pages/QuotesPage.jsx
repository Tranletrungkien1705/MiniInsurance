import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Badge, ExportToolbar, Flash, Modal } from '../components/UiShared'

const QUOTE_STORAGE_KEY = 'miniins_quote_detail_ctx'

export function QuotesPage({ notify }) {
  const nav = useNavigate()
  const [q, setQ] = useState({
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
  })
  const [matrix, setMatrix] = useState([])
  const [busy, setBusy] = useState(false)
  const [convertTarget, setConvertTarget] = useState(null)
  const [cust, setCust] = useState({ customerName: '', customerPhone: '', vehiclePlate: '', vehicleModel: 'Hyundai Tucson 2.0', lienholderBank: '', autoUw: false })

  // Vehicle Normalized Lookup + QR Cert Verify
  const [plateQuery, setPlateQuery] = useState('30A-123.45')
  const [lookupRes, setLookupRes] = useState(null)
  const [certCode, setCertCode] = useState('HDBH-2603-0001')
  const [certRes, setCertRes] = useState(null)

  const runQuote = async () => {
    setBusy(true)
    try {
      const r = await api.quoteMatrix({
        ...q,
        type: Number(q.type),
        vehicleYear: Number(q.vehicleYear),
        seatCount: Number(q.seatCount),
        sumInsured: Number(q.sumInsured),
        termMonths: Number(q.termMonths),
        deductibleAmount: Number(q.deductibleAmount),
        ncbLevel: Number(q.ncbLevel)
      })
      setMatrix(r.data || [])
      try { sessionStorage.setItem(QUOTE_STORAGE_KEY, JSON.stringify({ params: q })) } catch { /* ignore */ }
    } catch (e) {
      notify(false, e.message)
    } finally {
      setBusy(false)
    }
  }

  useEffect(() => {
    runQuote()
  }, [])

  const openQuoteDetail = (row) => {
    try { sessionStorage.setItem(QUOTE_STORAGE_KEY, JSON.stringify({ params: q })) } catch { /* ignore */ }
    nav(`/quotes/${row.insurerId}`, { state: { params: q, matrix } })
  }

  const doConvert = async () => {
    if (!cust.customerName.trim() || !cust.vehiclePlate.trim()) return notify(false, 'Cần tên khách hàng và biển số xe.')
    try {
      const r = await api.convertQuote({
        insurerId: convertTarget.insurerId,
        type: Number(q.type),
        sumInsured: convertTarget.sumInsured,
        premium: convertTarget.totalPayable,
        vehicleYear: Number(q.vehicleYear),
        seatCount: Number(q.seatCount),
        isCommercialUse: q.usageType !== 'NonCommercial',
        deductibleAmount: Number(q.deductibleAmount),
        ncbLevel: Number(q.ncbLevel),
        includesFloodClause: q.flood,
        includesTheftClause: q.theft,
        includesGenuineGarage: q.genuineGarage,
        ...cust
      })
      setConvertTarget(null)
      notify(true, r.data.msg || 'Đã chuyển báo giá thành hợp đồng.')
    } catch (e) {
      notify(false, e.message)
    }
  }

  const doLookup = async () => {
    try {
      const r = await api.vehicleLookup(plateQuery)
      setLookupRes(r.data)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const doVerifyCert = async () => {
    try {
      const r = await api.verifyCert(certCode, '')
      setCertRes(r.data)
    } catch (e) {
      setCertRes({ valid: false, error: e.message })
    }
  }

  return (
    <>
      <ExportToolbar
        title="Engine Báo giá So sánh Đa hãng (Underwriting Quote Matrix)"
        subtitle="Định phí chuẩn NĐ 67/2023 & Vật chất xe (NCB, ĐKBS, Khấu trừ, VAT 10%)"
        onNotify={notify}
        onExcel={() => api.exportCurrentTable(
          'xlsx',
          'Ma trận Báo giá Bảo hiểm Đa hãng',
          matrix.length > 0
            ? ['Mã hãng', 'Hãng Bảo hiểm', 'Tỷ lệ %', 'Phí chưa VAT', 'VAT (10%)', 'Quỹ 1%', 'Hoa hồng (%)', 'Tổng phí thanh toán', 'Ghi chú']
            : ['Tham số báo giá', 'Giá trị cấu hình'],
          matrix.length > 0
            ? matrix.map(r => [r.insurerCode, r.insurerName, r.effectiveRatePct, Number(r.netPremium || 0), Number(r.vatAmount || 0), Number(r.motorFundAmount || 0), r.commissionRatePct, Number(r.totalPayable || 0), r.formulaNote || ''])
            : [
                ['Nghiệp vụ BH', q.type === 0 ? 'TNDS bắt buộc' : q.type === 1 ? 'Vật chất thân vỏ' : 'Tai nạn người ngồi'],
                ['Phân nhóm xe', q.vehicleCategory],
                ['Mục đích sử dụng', q.usageType],
                ['Năm sản xuất / Số chỗ', `${q.vehicleYear} / ${q.seatCount} chỗ`],
                ['Giá trị xe / STBH (VNĐ)', Number(q.sumInsured || 0)],
                ['Mức miễn thường (VNĐ)', Number(q.deductibleAmount || 0)],
                ['Cấp NCB', q.ncbLevel],
                ['ĐKBS Thủy kích / Mất cắp / Gara', `${q.flood ? 'Có' : 'Không'} / ${q.theft ? 'Có' : 'Không'} / ${q.genuineGarage ? 'Có' : 'Không'}`]
              ],
          'BaoGiaDaHang'
        )}
        onPdf={() => api.exportCurrentTable(
          'pdf',
          'MA TRẬN BÁO GIÁ BẢO HIỂM ĐA HÃNG',
          matrix.length > 0
            ? ['Hãng Bảo hiểm', 'Tỷ lệ %', 'Phí chưa VAT', 'VAT', 'Hoa hồng', 'Tổng thanh toán']
            : ['Tham số báo giá', 'Giá trị cấu hình'],
          matrix.length > 0
            ? matrix.map(r => [`${r.insurerCode} - ${r.insurerName}`, `${r.effectiveRatePct}%`, fmtMoney(r.netPremium), fmtMoney(r.vatAmount), `${r.commissionRatePct}%`, fmtMoney(r.totalPayable)])
            : [
                ['Nghiệp vụ BH', q.type === 0 ? 'TNDS bắt buộc' : q.type === 1 ? 'Vật chất thân vỏ' : 'Tai nạn người ngồi'],
                ['Phân nhóm / Mục đích', `${q.vehicleCategory} · ${q.usageType}`],
                ['Năm SX / Số chỗ', `${q.vehicleYear} · ${q.seatCount} chỗ`],
                ['Giá trị xe / STBH', fmtMoney(q.sumInsured)],
                ['Mức miễn thường / NCB', `${fmtMoney(q.deductibleAmount)} · NCB ${q.ncbLevel}`]
              ]
        )}
      />

      <div className="card">
        <div className="card-header">
          <h3 className="card-title">1. Tham số Phương tiện &amp; Quyền lợi Báo giá</h3>
          <button type="button" className="btn sm" disabled={busy} onClick={runQuote}>
            {busy ? 'Đang tính phí...' : 'Tính & So sánh Tất cả Hãng BH'}
          </button>
        </div>
        <div className="form-grid">
          <div>
            <label>Nghiệp vụ bảo hiểm</label>
            <select value={q.type} onChange={e => setQ({ ...q, type: Number(e.target.value) })}>
              <option value={0}>TNDS bắt buộc (NĐ 67/2023)</option>
              <option value={1}>Vật chất thân vỏ ô tô</option>
              <option value={2}>Tai nạn người ngồi trên xe</option>
            </select>
          </div>
          <div>
            <label>Phân nhóm xe</label>
            <select value={q.vehicleCategory} onChange={e => setQ({ ...q, vehicleCategory: e.target.value })}>
              <option value="SedanUnder6">Sedan / CUV &lt;= 6 chỗ</option>
              <option value="SuvMpv6To11">SUV / MPV 7–11 chỗ</option>
              <option value="ElectricVehicle">Xe điện EV (IONIQ 5 / Pin)</option>
              <option value="Pickup">Pickup / Bán tải</option>
            </select>
          </div>
          <div>
            <label>Mục đích sử dụng</label>
            <select value={q.usageType} onChange={e => setQ({ ...q, usageType: e.target.value })}>
              <option value="NonCommercial">Gia đình / Không KDVT</option>
              <option value="RideHailingTaxi">Kinh doanh vận tải / Taxi</option>
              <option value="CommercialCargo">Vận tải hàng hóa</option>
            </select>
          </div>
          <div><label>Năm sản xuất</label><input type="number" value={q.vehicleYear} onChange={e => setQ({ ...q, vehicleYear: e.target.value })} /></div>
          <div><label>Số chỗ ngồi</label><input type="number" min="2" max="45" value={q.seatCount} onChange={e => setQ({ ...q, seatCount: e.target.value })} /></div>
          <div><label>Giá trị xe / STBH (₫)</label><input type="number" value={q.sumInsured} onChange={e => setQ({ ...q, sumInsured: e.target.value })} /></div>
          <div><label>Mức miễn thường (₫)</label>
            <select value={q.deductibleAmount} onChange={e => setQ({ ...q, deductibleAmount: Number(e.target.value) })}>
              <option value={500000}>500.000 ₫ (Chuẩn)</option>
              <option value={1000000}>1.000.000 ₫ (-5% phí)</option>
              <option value={2000000}>2.000.000 ₫ (-10% phí)</option>
            </select>
          </div>
          <div>
            <label>Cấp NCB (Thưởng/Phạt tổn thất)</label>
            <select value={q.ncbLevel} onChange={e => setQ({ ...q, ncbLevel: Number(e.target.value) })}>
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
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={q.flood} onChange={e => setQ({ ...q, flood: e.target.checked })} /><span>ĐKBS Thủy kích</span></label>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={q.theft} onChange={e => setQ({ ...q, theft: e.target.checked })} /><span>Mất cắp bộ phận</span></label>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={q.genuineGarage} onChange={e => setQ({ ...q, genuineGarage: e.target.checked })} /><span>Sửa chữa chính hãng MiniService</span></label>
        </div>

        {matrix.length > 0 && (
          <div className="table-wrap" style={{ marginTop: 14 }}>
            <table data-no-row-detail="true">
              <thead>
                <tr>
                  <th>Hãng Bảo hiểm</th>
                  <th className="right">Tỷ lệ %</th>
                  <th className="right">Phí chưa VAT</th>
                  <th className="right">VAT (10%)</th>
                  <th className="right">Quỹ 1%</th>
                  <th className="right">Hoa hồng (%)</th>
                  <th className="right">Tổng phí thanh toán</th>
                  <th>Ghi chú biểu phí</th>
                  <th>Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {matrix.map(r => (
                  <tr
                    key={r.insurerId}
                    className="clickable"
                    onClick={() => openQuoteDetail(r)}
                    onDoubleClick={() => { window.getSelection?.()?.removeAllRanges(); openQuoteDetail(r) }}
                  >
                    <td>
                      <button type="button" className="code-link" onClick={e => { e.stopPropagation(); openQuoteDetail(r) }}>{r.insurerCode}</button>
                      <span> — {r.insurerName} </span>
                      {r.isRecommended && <Badge text="Mặc định" css="primary" />}
                    </td>
                    <td className="right tnum">{r.effectiveRatePct}%</td>
                    <td className="right tnum">{fmtMoney(r.netPremium)}</td>
                    <td className="right tnum">{fmtMoney(r.vatAmount)}</td>
                    <td className="right tnum">{fmtMoney(r.motorFundAmount)}</td>
                    <td className="right tnum">{r.commissionRatePct}%</td>
                    <td className="right tnum"><b style={{ color: 'var(--brand)' }}>{fmtMoney(r.totalPayable)}</b></td>
                    <td className="muted" style={{ maxWidth: 260 }}>{r.formulaNote}</td>
                    <td onClick={e => e.stopPropagation()}>
                      <div className="row" style={{ gap: 4, flexWrap: 'nowrap' }}>
                        <button type="button" className="btn ghost xs" onClick={() => openQuoteDetail(r)}>Chi tiết</button>
                        <button type="button" className="btn xs" onClick={() => setConvertTarget(r)}>Chốt cấp đơn →</button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h3 className="card-title">2. Tra cứu Đa hợp đồng theo Biển số / VIN</h3>
            <span className="muted">Chuẩn hóa bỏ dấu &amp; cảnh báo Ngân hàng thụ hưởng</span>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <input style={{ flex: 1 }} value={plateQuery} onChange={e => setPlateQuery(e.target.value)} placeholder="VD: 30A12345 hoặc 30A-123.45" />
            <button type="button" className="btn sm" onClick={doLookup}>Tra cứu nhanh</button>
          </div>
          {lookupRes && (
            <div>
              {lookupRes.lienholderWarning && <Flash msg={{ ok: false, text: lookupRes.lienholderWarning }} />}
              <div className="muted" style={{ marginBottom: 6 }}>
                Biển chuẩn hóa: <b className="mono">{lookupRes.normalizedQuery}</b> · Hiệu lực: <b>{lookupRes.hasActiveCoverage ? 'Đang có BH' : 'Chưa có BH hiệu lực'}</b> · Số HĐ: <b>{lookupRes.policies?.length || 0}</b>
              </div>
              {lookupRes.policies?.length > 0 && (
                <div className="table-wrap">
                  <table data-no-row-detail="true">
                    <thead><tr><th>Mã HĐ</th><th>Loại BH</th><th>Hãng</th><th>Hiệu lực đến</th><th>Trạng thái</th></tr></thead>
                    <tbody>
                      {lookupRes.policies.map(p => (
                        <tr key={p.id} className="clickable" onClick={() => nav(`/policies/${p.id}`)}>
                          <td className="mono"><button type="button" className="code-link" onClick={e => { e.stopPropagation(); nav(`/policies/${p.id}`) }}>{p.code}</button></td>
                          <td>{p.type}</td>
                          <td>{p.insurerCode}</td>
                          <td>{p.endDate}</td>
                          <td>{p.status}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          )}
        </div>

        <div className="card">
          <div className="card-header">
            <h3 className="card-title">3. Xác thực Giấy chứng nhận Điện tử (QR NĐ 67/2023)</h3>
            <span className="muted">Cổng tra cứu công khai `/api/public/verify-cert`</span>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <input style={{ flex: 1 }} value={certCode} onChange={e => setCertCode(e.target.value)} placeholder="Số HĐBH-..." />
            <button type="button" className="btn ghost sm" onClick={doVerifyCert}>Kiểm tra QR</button>
          </div>
          {certRes && (
            <div className={`flash ${certRes.valid ? 'ok' : 'err'}`} style={{ display: 'block' }}>
              {certRes.error ? certRes.error : (
                <div>
                  <b>{certRes.valid ? 'CHỨNG NHẬN HỢP LỆ' : 'CHƯA/HẾT HIỆU LỰC'}</b> · {certRes.code} ({certRes.qrToken})<br />
                  Chủ xe: <b>{certRes.customerName}</b> · Biển số: <b>{certRes.vehiclePlate}</b> · Hãng: {certRes.insurerName}<br />
                  Hiệu lực: {certRes.startDate} → {certRes.endDate} · Trạng thái: <b>{certRes.status}</b>
                </div>
              )}
            </div>
          )}
        </div>
      </div>

      {convertTarget && (
        <Modal title={`Tạo Hợp đồng từ Báo giá — ${convertTarget.insurerName}`} onClose={() => setConvertTarget(null)}
          foot={<>
            <button type="button" className="btn gray sm" onClick={() => setConvertTarget(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={doConvert}>Xác nhận Tạo Hợp đồng</button>
          </>}>
          <div className="dl">
            <div className="dl-item"><span className="k">Hãng BH chọn</span><span className="v">{convertTarget.insurerName}</span></div>
            <div className="dl-item"><span className="k">Số tiền BH</span><span className="v">{fmtMoney(convertTarget.sumInsured)}</span></div>
            <div className="dl-item"><span className="k">Tổng phí thanh toán</span><span className="v" style={{ color: 'var(--brand)' }}><b>{fmtMoney(convertTarget.totalPayable)}</b></span></div>
          </div>
          <div className="form-grid">
            <div><label>Tên khách hàng / Chủ xe *</label><input value={cust.customerName} onChange={e => setCust({ ...cust, customerName: e.target.value })} /></div>
            <div><label>Số điện thoại</label><input value={cust.customerPhone} onChange={e => setCust({ ...cust, customerPhone: e.target.value })} /></div>
            <div><label>Biển số xe *</label><input value={cust.vehiclePlate} onChange={e => setCust({ ...cust, vehiclePlate: e.target.value })} placeholder="30K-..." /></div>
            <div><label>Mẫu xe</label><input value={cust.vehicleModel} onChange={e => setCust({ ...cust, vehicleModel: e.target.value })} /></div>
            <div><label>Ngân hàng thụ hưởng</label><input value={cust.lienholderBank} onChange={e => setCust({ ...cust, lienholderBank: e.target.value })} placeholder="BIDV / Vietcombank..." /></div>
          </div>
          {Number(q.type) === 0 && (
            <label className="row" style={{ marginTop: 10 }}>
              <input type="checkbox" checked={cust.autoUw} onChange={e => setCust({ ...cust, autoUw: e.target.checked })} />
              <span>Bật Auto-UW cho đơn TNDS bắt buộc NĐ 67/2023</span>
            </label>
          )}
        </Modal>
      )}
    </>
  )
}
