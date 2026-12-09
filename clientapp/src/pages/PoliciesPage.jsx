import React, { useEffect, useState } from 'react'
import { api, fmtDate, fmtDateInput, fmtMoney, STATUS, TYPES } from '../api'
import { Icon, WorkflowStepper } from '../components/EnterprisePrimitives'
import { Pagination } from '../components/Pagination'
import { Tt78XmlModal } from '../components/Tt78XmlModal'
import { Badge, ConfirmModal, Drawer, ExportToolbar, Flash, Modal } from '../components/UiShared'

export function PoliciesPage({ notify }) {
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [status, setStatus] = useState('')
  const [category, setCategory] = useState('all')
  const [q, setQ] = useState('')
  const [openId, setOpenId] = useState(null)
  const [formTarget, setFormTarget] = useState(null) // null | {} (create) | policyObj (edit)
  const [confirmDelete, setConfirmDelete] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.policies({ status: status === '' ? null : Number(status), q, category, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => { load(page, pageSize) }, [status, category, page, pageSize])

  const search = () => {
    setPage(1)
    load(1, pageSize)
  }

  const startEdit = async (e, p) => {
    e.stopPropagation()
    try {
      const r = await api.policy(p.id)
      setFormTarget(r.data)
    } catch (err) {
      notify(false, err.message)
    }
  }

  const doDelete = async () => {
    try {
      const r = await api.deletePolicy(confirmDelete.id)
      setConfirmDelete(null)
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (err) {
      setConfirmDelete(null)
      notify(false, err.message)
    }
  }

  const runSweep = async () => {
    try {
      const r = await api.sweepExpired()
      notify(true, `Đã quét hợp đồng quá hạn: ${r.data.sweptCount} hợp đồng chuyển Hết hạn.`)
      load(page, pageSize)
    } catch (err) {
      notify(false, err.message)
    }
  }

  const printCert = async (e, p) => {
    e.stopPropagation()
    try { await api.exportPolicyCertificate(p.id, p.code) }
    catch (err) { notify(false, err.message) }
  }

  return (
    <>
      <div className="filter-bar">
        <div className="f-item"><label>Tìm số HĐ / Khách hàng / Biển số</label><input placeholder="VD: 30A-123.45, Nguyễn Văn An..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && search()} /></div>
        <div className="f-item" style={{ maxWidth: 175 }}>
          <label>Phân loại sản phẩm</label>
          <select value={category} onChange={e => { setPage(1); setCategory(e.target.value) }}>
            <option value="all">Tất cả (Motor + Cargo)</option>
            <option value="Motor">Xe cơ giới (Motor)</option>
            <option value="MarineCargo">Hàng hóa XNK (CIF)</option>
          </select>
        </div>
        <div className="f-item" style={{ maxWidth: 165 }}>
          <label>Trạng thái</label>
          <select value={status} onChange={e => { setPage(1); setStatus(e.target.value) }}>
            <option value="">Tất cả</option>
            {STATUS.map((s, i) => <option key={i} value={i}>{s}</option>)}
          </select>
        </div>
        <button type="button" className="btn ghost sm" onClick={search}>Tìm kiếm</button>
        <button type="button" className="btn sm" onClick={() => setFormTarget({})}>+ Cấp Hợp đồng BH</button>
      </div>

      <ExportToolbar
        title="Quản lý Hợp đồng Bảo hiểm & Thu phí"
        subtitle="Quy tắc Anti-Bypass UW: Bắt buộc Duyệt Thẩm định (UW Approved) trước khi kích hoạt"
        onNotify={notify}
        onExcel={() => api.exportCurrentTable(
          'xlsx',
          'Danh sách Hợp đồng Bảo hiểm & Thu phí',
          ['Số HĐ', 'Khách hàng', 'Biển số', 'Dòng xe', 'Hãng BH', 'Loại BH', 'STBH (VNĐ)', 'Phí BH (VNĐ)', 'Đã thu (VNĐ)', 'Hết hạn', 'Thẩm định', 'Trạng thái'],
          (paged.items || []).map(p => [p.code, p.customerName, p.vehiclePlate, p.vehicleModel || '', p.insurer || '', p.type || '', Number(p.sumInsured || 0), Number(p.premium || 0), Number(p.paid || 0), fmtDate(p.endDate), p.underwritingText || '', p.statusText || '']),
          'HopDongBaoHiem'
        )}
        onPdf={() => api.exportCurrentTable(
          'pdf',
          'DANH SÁCH HỢP ĐỒNG BẢO HIỂM & THU PHÍ',
          ['Số HĐ', 'Khách hàng', 'Biển số', 'Hãng BH', 'Loại BH', 'Phí BH', 'Đã thu', 'Hết hạn', 'Trạng thái'],
          (paged.items || []).map(p => [p.code, p.customerName, p.vehiclePlate, p.insurer || '', p.type || '', fmtMoney(p.premium), fmtMoney(p.paid), fmtDate(p.endDate), p.statusText || ''])
        )}
      >
        <button type="button" className="btn ghost sm" onClick={runSweep} title="Quét thủ công hợp đồng quá hạn">
          <Icon name="refresh" size={14} /><span>Quét hết hạn</span>
        </button>
      </ExportToolbar>

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Số HĐ</th>
                <th>Khách hàng</th>
                <th>Biển số / Xe</th>
                <th>Hãng BH</th>
                <th>Loại BH</th>
                <th>Thẩm định</th>
                <th className="right">Phí BH</th>
                <th>Hết hạn</th>
                <th>Trạng thái</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(p => (
                <tr key={p.id} className="clickable" onClick={() => setOpenId(p.id)}>
                  <td className="mono">
                    <b>{p.code}</b>
                    {p.productCategory === 'MarineCargo' && <div><Badge text="Cargo CIF" css="info" /></div>}
                  </td>
                  <td>
                    <b>{p.customerName}</b>
                    {p.lienholderBank && <div className="muted">Bank: {p.lienholderBank}</div>}
                  </td>
                  <td>
                    <span className="mono">{p.vehiclePlate}</span>
                    <div className="muted">{p.vehicleModel || '—'} ({p.vehicleYear})</div>
                  </td>
                  <td>{p.insurer}</td>
                  <td>{p.type}</td>
                  <td><span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span></td>
                  <td className="right tnum"><b>{fmtMoney(p.premium)}</b><div className="muted">Đã thu: {fmtMoney(p.paid)}</div></td>
                  <td>
                    {fmtDate(p.endDate)}
                    {p.expiringSoon && <span className="badge warning" style={{ marginLeft: 4 }}>{p.daysToExpiry}N</span>}
                    {p.isOverdue && <span className="badge danger" style={{ marginLeft: 4 }}>Quá hạn</span>}
                  </td>
                  <td><Badge text={p.statusText} css={p.statusCss} /></td>
                  <td onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ gap: 4, flexWrap: 'nowrap' }}>
                      <button type="button" className="btn ghost xs" onClick={e => printCert(e, p)} title="In Giấy chứng nhận">GCN (.pdf)</button>
                      <button type="button" className="btn ghost xs" onClick={e => startEdit(e, p)}>Sửa</button>
                      <button type="button" className="btn danger xs" onClick={() => setConfirmDelete(p)}>Xóa</button>
                    </div>
                  </td>
                </tr>
              ))}
              {paged.items.length === 0 && <tr><td colSpan={10} className="muted">Không có hợp đồng phù hợp.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination
          page={paged.page}
          pageSize={paged.pageSize}
          total={paged.total}
          totalPages={paged.totalPages}
          onPageChange={p => setPage(p)}
          onPageSizeChange={ps => { setPageSize(ps); setPage(1) }}
        />
      </div>

      {openId && <PolicyDrawer id={openId} notify={notify} onClose={() => setOpenId(null)} onChanged={() => load(page, pageSize)} />}

      {formTarget && (
        <PolicyFormModal
          initial={formTarget.id ? formTarget : null}
          onClose={() => setFormTarget(null)}
          onSaved={(msg) => { setFormTarget(null); notify(true, msg); load(page, pageSize) }}
          onErr={(err) => notify(false, err)}
        />
      )}

      {confirmDelete && (
        <ConfirmModal
          title="Xác nhận xóa Hợp đồng"
          message={`Bạn có chắc muốn xóa hợp đồng ${confirmDelete.code} (${confirmDelete.customerName})? Chỉ xóa được hợp đồng chưa kích hoạt và chưa phát sinh thu phí/bồi thường.`}
          onConfirm={doDelete}
          onCancel={() => setConfirmDelete(null)}
        />
      )}
    </>
  )
}

export function PolicyDrawer({ id, notify, onClose, onChanged }) {
  const [p, setP] = useState(null)
  const [msg, setMsg] = useState(null)
  const [pay, setPay] = useState('')
  const [method, setMethod] = useState('Chuyển khoản')
  const [uwNote, setUwNote] = useState('')
  const [claim, setClaim] = useState({ incidentDate: new Date().toISOString().slice(0, 10), description: '', claimAmount: '', garageName: '' })
  const [cancelPreview, setCancelPreview] = useState(null)
  const [cancelReason, setCancelReason] = useState('')
  const [xmlReceiptId, setXmlReceiptId] = useState(null)
  const [voidTarget, setVoidTarget] = useState(null)
  const [voidReason, setVoidReason] = useState('')

  const load = () => api.policy(id).then(r => setP(r.data)).catch(e => notify?.(false, e.message))
  useEffect(() => { load() }, [id])

  const flash = (ok, text) => {
    setMsg({ ok, text })
    notify?.(ok, text)
    setTimeout(() => setMsg(null), 4500)
  }

  const act = async (fn, okMsg) => {
    try {
      const r = await fn()
      flash(true, r.data?.msg || okMsg || 'Thao tác thành công.')
      load()
      onChanged?.()
    } catch (e) {
      flash(false, e.message)
    }
  }

  const openCancelModal = async () => {
    try {
      const r = await api.cancelPreview(id)
      setCancelPreview(r.data)
    } catch (e) {
      flash(false, e.message)
    }
  }

  const confirmCancel = async () => {
    await act(() => api.cancel(id, { reason: cancelReason || 'Hủy theo yêu cầu khách hàng' }))
    setCancelPreview(null)
  }

  if (!p) return <Drawer title="Đang tải hợp đồng..." onClose={onClose}><span className="muted">Đang tải...</span></Drawer>

  const stepIdx = p.status === 1 ? (p.claims.length > 0 ? 3 : 2) : (p.underwritingStatus === 1 ? 1 : 0)

  return (
    <Drawer title={`${p.code} — ${p.customerName}`} onClose={onClose}
      foot={<>
        <button type="button" className="btn ghost sm" onClick={() => api.exportPolicyCertificate(id, p.code).catch(e => flash(false, e.message))}>In Giấy chứng nhận (.pdf)</button>
        <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
        {p.status !== 3 && <button type="button" className="btn danger sm" onClick={openCancelModal}>Hủy &amp; Hoàn phí ngắn hạn</button>}
      </>}>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="row" style={{ marginBottom: 10 }}>
        <Badge text={p.statusText} css={p.statusCss} />
        <span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span>
        <span className="badge primary">{p.typeText}</span>
        <span className="badge secondary">{p.categoryText}</span>
        {p.lienholderBank && <span className="badge warning">Thụ hưởng: {p.lienholderBank}</span>}
      </div>

      <WorkflowStepper steps={['Tạo HĐ & Tính phí', 'Thẩm định (UW)', 'Thu phí & Kích hoạt', 'Bồi thường']} currentIdx={stepIdx} />

      <div className="dl">
        <div className="dl-item"><span className="k">Xe / Biển số</span><span className="v"><span className="mono">{p.vehiclePlate}</span> · {p.vehicleModel || '—'} ({p.vehicleYear})</span></div>
        <div className="dl-item"><span className="k">Công ty BH</span><span className="v">{p.insurer}</span></div>
        <div className="dl-item"><span className="k">Số tiền bảo hiểm</span><span className="v tnum">{fmtMoney(p.sumInsured)}</span></div>
        <div className="dl-item"><span className="k">Phí BH / Đã thu</span><span className="v tnum"><b>{fmtMoney(p.premium)}</b> ({fmtMoney(p.paid)})</span></div>
        <div className="dl-item"><span className="k">Thời hạn hiệu lực</span><span className="v">{fmtDate(p.startDate)} → {fmtDate(p.endDate)}</span></div>
        <div className="dl-item"><span className="k">Thông số gói</span><span className="v">{p.seatCount} chỗ · {(p.isCommercialUse ? 'KDVT' : 'Gia đình')} · KT {fmtMoney(p.deductibleAmount)}</span></div>
      </div>

      {p.underwritingStatus === 0 && p.status !== 3 && (
        <>
          <div className="section-h">Thẩm định Hợp đồng (Underwriting Gate)</div>
          <div className="row">
            <input placeholder="Ghi chú thẩm định (ảnh 4 góc, VIN, Odo...)" value={uwNote} onChange={e => setUwNote(e.target.value)} style={{ flex: 1 }} />
            <button type="button" className="btn success sm" onClick={() => act(() => api.underwrite(id, { approve: true, by: 'Giám định viên', note: uwNote || 'Đủ điều kiện cấp đơn' }))}>Duyệt thẩm định</button>
            <button type="button" className="btn danger sm" onClick={() => act(() => api.underwrite(id, { approve: false, by: 'Giám định viên', note: uwNote || 'Không đạt thẩm định' }))}>Từ chối</button>
          </div>
        </>
      )}

      {p.status === 0 && p.underwritingStatus !== 2 && (
        <>
          <div className="section-h">Ghi nhận Thu phí {p.underwritingStatus === 0 ? '(Tạm thu On-Hold — chưa tự kích hoạt)' : '& Kích hoạt'}</div>
          {p.underwritingStatus === 0 && (
            <p className="muted" style={{ color: 'var(--warn)', marginTop: 0 }}>
              Lưu ý: Hợp đồng đang Chờ thẩm định. Tiền thu sẽ lưu dạng Deposit On-Hold và chỉ kích hoạt sau khi UW Approved.
            </p>
          )}
          <div className="row">
            <input type="number" style={{ maxWidth: 180 }} value={pay} onChange={e => setPay(e.target.value)} placeholder={String(Math.max(0, p.premium - p.paid))} />
            <select style={{ maxWidth: 160 }} value={method} onChange={e => setMethod(e.target.value)}>
              <option value="Chuyển khoản">Chuyển khoản</option>
              <option value="Tiền mặt">Tiền mặt</option>
              <option value="VietQR">VietQR</option>
            </select>
            <button type="button" className="btn sm" onClick={() => act(() => api.receipt(id, { amount: Number(pay || Math.max(0, p.premium - p.paid)), method }))}>Ghi thu phí</button>
          </div>
        </>
      )}

      {p.receipts.length > 0 && (
        <>
          <div className="section-h">Biên nhận thu / hoàn phí ({p.receipts.length})</div>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Ngày</th><th>Loại</th><th>Hình thức</th><th className="right">Số tiền</th><th>Thao tác</th></tr></thead>
              <tbody>
                {p.receipts.map((r, i) => (
                  <tr key={r.id || i} style={r.isVoided ? { opacity: 0.55, textDecoration: 'line-through' } : undefined}>
                    <td>{fmtDate(r.paidAt)}</td>
                    <td>
                      <Badge text={r.isVoided ? 'Đã Void' : (r.receiptType || 'Payment')} css={r.isVoided ? 'danger' : r.receiptType === 'DepositOnHold' ? 'warning' : r.receiptType === 'Refund' ? 'danger' : 'success'} />
                    </td>
                    <td>{r.method}</td>
                    <td className="right tnum">{fmtMoney(r.amount)}</td>
                    <td>
                      <div className="row" style={{ gap: 4 }}>
                        {!r.isVoided && r.amount > 0 && (
                          <>
                            <button type="button" className="btn ghost xs" onClick={() => setXmlReceiptId(r.id)}>XML TT78</button>
                            <button type="button" className="btn danger xs" onClick={() => { setVoidReason(''); setVoidTarget(r) }}>Void</button>
                          </>
                        )}
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      <div className="section-h">Yêu cầu bồi thường ({p.claims.length})</div>
      {p.claims.length > 0 && (
        <div className="table-wrap" style={{ marginBottom: 10 }}>
          <table>
            <thead><tr><th>Mã</th><th>Sự cố</th><th className="right">Yêu cầu</th><th className="right">Duyệt</th><th>Trạng thái</th></tr></thead>
            <tbody>
              {p.claims.map(c => (
                <tr key={c.id}>
                  <td className="mono"><b>{c.code}</b></td>
                  <td>{c.description}</td>
                  <td className="right tnum">{fmtMoney(c.claimAmount)}</td>
                  <td className="right tnum">{c.assessedAmount != null ? fmtMoney(c.assessedAmount) : '—'}</td>
                  <td><Badge text={c.statusText} css={c.statusCss} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {p.status === 1 && (
        <div className="form-grid" style={{ marginTop: 8 }}>
          <div><label>Ngày sự cố</label><input type="date" value={claim.incidentDate} onChange={e => setClaim({ ...claim, incidentDate: e.target.value })} /></div>
          <div><label>Xưởng tiếp nhận</label><input placeholder="VD: MiniService Cầu Giấy" value={claim.garageName} onChange={e => setClaim({ ...claim, garageName: e.target.value })} /></div>
          <div style={{ gridColumn: '1 / -1' }}><label>Mô tả sự cố *</label><input placeholder="Mô tả chi tiết vị trí va chạm..." value={claim.description} onChange={e => setClaim({ ...claim, description: e.target.value })} /></div>
          <div><label>Số tiền yêu cầu (₫) *</label><input type="number" value={claim.claimAmount} onChange={e => setClaim({ ...claim, claimAmount: e.target.value })} /></div>
          <div style={{ alignSelf: 'flex-end' }}>
            <button type="button" className="btn warning sm" onClick={() => act(async () => {
              const r = await api.fileClaim(id, { incidentDate: claim.incidentDate, description: claim.description, claimAmount: Number(claim.claimAmount || 0), garageName: claim.garageName })
              setClaim({ incidentDate: new Date().toISOString().slice(0, 10), description: '', claimAmount: '', garageName: '' })
              return r
            }, 'Đã tiếp nhận FNOL bồi thường.')}>+ Khai báo FNOL</button>
          </div>
        </div>
      )}

      {cancelPreview && (
        <Modal title={`Xem trước Hủy hợp đồng & Hoàn phí — ${cancelPreview.policyCode}`} onClose={() => setCancelPreview(null)} top
          foot={<>
            <button type="button" className="btn gray sm" onClick={() => setCancelPreview(null)}>Đóng</button>
            <button type="button" className="btn danger sm" onClick={confirmCancel}>Xác nhận Hủy hợp đồng</button>
          </>}>
          <div className="dl">
            <div className="dl-item"><span className="k">Đã thu phí</span><span className="v tnum">{fmtMoney(cancelPreview.paidAmount)}</span></div>
            <div className="dl-item"><span className="k">Số ngày còn lại</span><span className="v">{cancelPreview.remainingDays} / {cancelPreview.totalDays} ngày</span></div>
            <div className="dl-item"><span className="k">Hoàn phí ngắn hạn ({cancelPreview.shortRateFactorPct}%)</span><span className="v tnum" style={{ color: 'var(--brand)' }}><b>{fmtMoney(cancelPreview.refundAmount)}</b></span></div>
          </div>
          <Flash msg={{ ok: cancelPreview.canRefund, text: cancelPreview.message }} />
          <div>
            <label>Lý do hủy hợp đồng</label>
            <input value={cancelReason} onChange={e => setCancelReason(e.target.value)} placeholder="VD: Khách bán xe / Yêu cầu chấm dứt trước hạn..." />
          </div>
        </Modal>
      )}
      {voidTarget && (
        <Modal title={`Hủy / Đảo Biên nhận #${voidTarget.id}`} onClose={() => setVoidTarget(null)} top
          foot={<>
            <button type="button" className="btn gray sm" onClick={() => setVoidTarget(null)}>Đóng</button>
            <button type="button" className="btn danger sm" onClick={async () => {
              await act(() => api.voidReceipt(voidTarget.id, { by: 'Kế toán trưởng', reason: voidReason || 'Đảo bút toán thu phí nhập sai' }))
              setVoidTarget(null)
            }}>Xác nhận Void Biên nhận</button>
          </>}>
          <p style={{ marginTop: 0 }}>Biên nhận trị giá <b>{fmtMoney(voidTarget.amount)}</b> sẽ bị đảo (không xóa khỏi sổ kế toán) và tự động thu hồi bút toán hoa hồng liên quan nếu có.</p>
          <div><label>Lý do hủy/đảo *</label><input value={voidReason} onChange={e => setVoidReason(e.target.value)} placeholder="VD: Nhập sai phương thức chuyển khoản..." /></div>
        </Modal>
      )}
      {xmlReceiptId !== null && <Tt78XmlModal receiptId={xmlReceiptId} onClose={() => setXmlReceiptId(null)} notify={notify} />}
    </Drawer>
  )
}

function PolicyFormModal({ initial, onClose, onSaved, onErr }) {
  const isEdit = Boolean(initial?.id)
  const [insurers, setInsurers] = useState([])
  const [f, setF] = useState(() => initial ? {
    customerName: initial.customerName || '',
    customerPhone: initial.customerPhone || '',
    vehiclePlate: initial.vehiclePlate || '',
    vehicleModel: initial.vehicleModel || '',
    vehicleYear: initial.vehicleYear || new Date().getFullYear(),
    insurerId: initial.insurerId || '',
    type: initial.type ?? 1,
    sumInsured: initial.sumInsured ?? 560000000,
    premium: initial.premium ?? 7560000,
    startDate: fmtDateInput(initial.startDate) || new Date().toISOString().slice(0, 10),
    endDate: fmtDateInput(initial.endDate) || new Date(new Date().setFullYear(new Date().getFullYear() + 1)).toISOString().slice(0, 10),
    seatCount: initial.seatCount ?? 5,
    isCommercialUse: Boolean(initial.isCommercialUse),
    deductibleAmount: initial.deductibleAmount ?? 500000,
    ncbLevel: initial.ncbLevel ?? 0,
    includesFloodClause: Boolean(initial.includesFloodClause),
    includesTheftClause: Boolean(initial.includesTheftClause),
    includesGenuineGarage: Boolean(initial.includesGenuineGarage),
    lienholderBank: initial.lienholderBank || '',
    productCategory: initial.productCategory || 'Motor',
    note: initial.note || ''
  } : {
    customerName: '', customerPhone: '', vehiclePlate: '', vehicleModel: 'Hyundai Accent 1.5 AT', vehicleYear: new Date().getFullYear(),
    insurerId: '', type: 1, sumInsured: 560000000, premium: 7560000,
    startDate: new Date().toISOString().slice(0, 10),
    endDate: new Date(new Date().setFullYear(new Date().getFullYear() + 1)).toISOString().slice(0, 10),
    seatCount: 5, isCommercialUse: false, deductibleAmount: 500000, ncbLevel: 0,
    includesFloodClause: false, includesTheftClause: false, includesGenuineGarage: false,
    lienholderBank: '', productCategory: 'Motor', note: ''
  })
  const [calcInfo, setCalcInfo] = useState(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    api.insurers({ isActive: true }).then(r => {
      const list = Array.isArray(r.data) ? r.data : r.data.items || []
      setInsurers(list)
      if (!isEdit && list[0]) setF(s => ({ ...s, insurerId: s.insurerId || list[0].id }))
    })
  }, [])

  const recalc = (next) => {
    api.calcPremium({
      type: Number(next.type),
      sumInsured: Number(next.sumInsured || 0),
      vehicleYear: Number(next.vehicleYear || 2026),
      termMonths: 12,
      seatCount: Number(next.seatCount || 5),
      isCommercial: Boolean(next.isCommercialUse),
      deductible: Number(next.deductibleAmount || 500000),
      ncbLevel: Number(next.ncbLevel || 0),
      flood: Boolean(next.includesFloodClause),
      theft: Boolean(next.includesTheftClause),
      genuineGarage: Boolean(next.includesGenuineGarage)
    }).then(r => {
      setCalcInfo(r.data)
      setF(s => ({ ...s, premium: r.data.premium, sumInsured: Number(next.type) === 0 ? r.data.sumInsured : s.sumInsured }))
    }).catch(() => {})
  }

  const up = (k, v) => {
    const next = { ...f, [k]: v }
    setF(next)
    if (['type', 'sumInsured', 'vehicleYear', 'seatCount', 'isCommercialUse', 'deductibleAmount', 'ncbLevel', 'includesFloodClause', 'includesTheftClause', 'includesGenuineGarage'].includes(k)) {
      recalc(next)
    }
  }

  const save = async () => {
    setErr('')
    const payload = {
      ...f,
      insurerId: Number(f.insurerId),
      type: Number(f.type),
      vehicleYear: Number(f.vehicleYear),
      sumInsured: Number(f.sumInsured),
      premium: Number(f.premium),
      seatCount: Number(f.seatCount),
      deductibleAmount: Number(f.deductibleAmount),
      ncbLevel: Number(f.ncbLevel)
    }
    try {
      if (isEdit) {
        const r = await api.updatePolicy(initial.id, payload)
        onSaved(r.data.msg || `Đã cập nhật hợp đồng ${initial.code}.`)
      } else {
        await api.createPolicy(payload)
        onSaved('Đã tạo hợp đồng mới (Chờ thẩm định UW & Thu phí).')
      }
    } catch (e) {
      setErr(e.message)
      onErr?.(e.message)
    }
  }

  return (
    <Modal title={isEdit ? `Chỉnh sửa Hợp đồng ${initial.code}` : 'Cấp Hợp đồng Bảo hiểm (Tính phí NĐ 67/2023 + NCB)'} onClose={onClose}
      foot={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>{isEdit ? 'Lưu thay đổi' : 'Tạo Hợp đồng'}</button></>}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="form-grid">
        <div><label>Khách hàng *</label><input value={f.customerName} onChange={e => up('customerName', e.target.value)} /></div>
        <div><label>Số điện thoại</label><input value={f.customerPhone} onChange={e => up('customerPhone', e.target.value)} /></div>
        <div><label>Biển số xe / Mã lô *</label><input value={f.vehiclePlate} onChange={e => up('vehiclePlate', e.target.value)} placeholder="30K-..." /></div>
        <div><label>Dòng xe / Năm SX</label><div className="row"><input value={f.vehicleModel} onChange={e => up('vehicleModel', e.target.value)} style={{ flex: 2 }} /><input type="number" value={f.vehicleYear} onChange={e => up('vehicleYear', e.target.value)} style={{ maxWidth: 85 }} /></div></div>
        <div><label>Công ty BH</label><select value={f.insurerId} onChange={e => up('insurerId', e.target.value)}>{insurers.map(i => <option key={i.id} value={i.id}>{i.name}</option>)}</select></div>
        <div><label>Loại hình BH</label><select value={f.type} onChange={e => up('type', e.target.value)}>{TYPES.map((t, i) => <option key={i} value={i}>{t}</option>)}</select></div>
        <div><label>Số chỗ ngồi</label><input type="number" min="2" max="45" value={f.seatCount} onChange={e => up('seatCount', e.target.value)} /></div>
        <div>
          <label>Mục đích sử dụng</label>
          <select value={f.isCommercialUse ? '1' : '0'} onChange={e => up('isCommercialUse', e.target.value === '1')}>
            <option value="0">Xe gia đình (Không KDVT)</option>
            <option value="1">Kinh doanh vận tải (KDVT / Taxi)</option>
          </select>
        </div>
        <div><label>Số tiền bảo hiểm (₫)</label><input type="number" value={f.sumInsured} onChange={e => up('sumInsured', e.target.value)} /></div>
        <div>
          <label>Mức khấu trừ (₫)</label>
          <select value={f.deductibleAmount} onChange={e => up('deductibleAmount', e.target.value)}>
            <option value={500000}>500.000 ₫ (Tiêu chuẩn)</option>
            <option value={1000000}>1.000.000 ₫ (-5% phí)</option>
            <option value={2000000}>2.000.000 ₫ (-10% phí)</option>
          </select>
        </div>
        <div>
          <label>Hệ số NCB (Lịch sử tổn thất)</label>
          <select value={f.ncbLevel} onChange={e => up('ncbLevel', e.target.value)}>
            <option value={3}>NCB +3 (3 năm không BT: -25%)</option>
            <option value={2}>NCB +2 (2 năm không BT: -15%)</option>
            <option value={1}>NCB +1 (1 năm không BT: -10%)</option>
            <option value={0}>Chuẩn (0%)</option>
            <option value={-1}>Malus -1 (1 vụ BT: +15%)</option>
            <option value={-2}>Malus -2 (&gt;= 2 vụ BT: +30%)</option>
          </select>
        </div>
        <div><label>Phí bảo hiểm tính được (₫)</label><input type="number" value={f.premium} onChange={e => up('premium', e.target.value)} /></div>
        <div><label>Hiệu lực từ</label><input type="date" value={f.startDate} onChange={e => up('startDate', e.target.value)} /></div>
        <div><label>Hiệu lực đến</label><input type="date" value={f.endDate} onChange={e => up('endDate', e.target.value)} /></div>
        <div><label>Ngân hàng thụ hưởng (Lienholder)</label><input value={f.lienholderBank} onChange={e => up('lienholderBank', e.target.value)} placeholder="VD: BIDV, Vietcombank..." /></div>
        <div>
          <label>Phân loại danh mục</label>
          <select value={f.productCategory} onChange={e => up('productCategory', e.target.value)}>
            <option value="Motor">Xe cơ giới (Motor)</option>
            <option value="MarineCargo">Hàng hóa XNK (CIF)</option>
          </select>
        </div>
      </div>

      {Number(f.type) === 1 && (
        <div className="row" style={{ marginTop: 10 }}>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={f.includesFloodClause} onChange={e => up('includesFloodClause', e.target.checked)} /><span>ĐKBS Thủy kích (+0.10%)</span></label>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={f.includesTheftClause} onChange={e => up('includesTheftClause', e.target.checked)} /><span>Mất cắp bộ phận (+0.10%)</span></label>
          <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={f.includesGenuineGarage} onChange={e => up('includesGenuineGarage', e.target.checked)} /><span>Sửa chữa chính hãng (+0.10%)</span></label>
        </div>
      )}

      <div style={{ marginTop: 10 }}><label>Ghi chú hợp đồng</label><input value={f.note} onChange={e => up('note', e.target.value)} /></div>
      {calcInfo && (
        <div className="flash ok" style={{ marginTop: 10, marginBottom: 0 }}>
          <span><b>Công thức:</b> {calcInfo.formulaNote}</span>
        </div>
      )}
    </Modal>
  )
}
