import React, { useEffect, useMemo, useState } from 'react'
import { api, CLAIM_STATUS_OPTIONS, fmtDate, fmtDateInput, fmtMoney } from '../api'
import { WorkflowStepper } from '../components/EnterprisePrimitives'
import { Pagination } from '../components/Pagination'
import { Badge, ConfirmModal, Drawer, ExportToolbar, Flash, Modal } from '../components/UiShared'

const CLAIM_STEPS = ['1. Tiếp nhận FNOL', '2. Giám định hiện trường', '3. Báo giá Gara', '4. Duyệt L1/L2', '5. Chi trả UNC']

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

export function ClaimsPage({ notify }) {
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
  const [selectedId, setSelectedId] = useState(null)
  const [editing, setEditing] = useState(null)
  const [confirmDelete, setConfirmDelete] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.claims({ status: status === '' ? null : Number(status), q, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => { load(page, pageSize) }, [status, page, pageSize])

  const search = () => {
    setPage(1)
    load(1, pageSize)
  }

  const printAssessment = async (e, c) => {
    e.stopPropagation()
    try { await api.exportClaimAssessment(c.id, c.code) }
    catch (err) { notify(false, err.message) }
  }

  const doDelete = async () => {
    try {
      const r = await api.deleteClaim(confirmDelete.id)
      setConfirmDelete(null)
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (err) {
      setConfirmDelete(null)
      notify(false, err.message)
    }
  }

  return (
    <>
      <div className="filter-bar">
        <div className="f-item"><label>Tìm mã BT / Hợp đồng / Biển số</label><input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && search()} placeholder="VD: BT-2603..., 30A..." /></div>
        <div className="f-item" style={{ maxWidth: 200 }}>
          <label>Trạng thái bồi thường</label>
          <select value={status} onChange={e => { setPage(1); setStatus(e.target.value) }}>
            <option value="">Tất cả</option>
            {CLAIM_STATUS_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
          </select>
        </div>
        <button type="button" className="btn ghost sm" onClick={search}>Lọc hồ sơ</button>
      </div>

      <ExportToolbar
        title="Quy trình Bồi thường 5 bước: FNOL → Giám định → Báo giá Gara → Duyệt L1/L2 → Chi trả UNC"
        subtitle="Tự động kiểm soát hạn mức L1 (<= 30tr) / L2 (> 30tr) và Khóa Giải chấp Ngân hàng"
        onNotify={notify}
        onExcel={() => api.exportCurrentTable(
          'xlsx',
          'Hồ sơ Bồi thường Bảo hiểm 5 bước',
          ['Mã BT', 'Số HĐ', 'Khách hàng', 'Biển số', 'Sự cố tổn thất', 'GĐV', 'Gara', 'YC bồi thường', 'Duyệt ròng', 'Trạng thái'],
          (paged.items || []).map(c => [c.code, c.policyCode, c.customerName, c.vehiclePlate, c.description, c.surveyorName || '', c.garageName || '', Number(c.claimAmount || 0), Number((c.netApprovedAmount ?? c.assessedAmount) || 0), c.statusText || '']),
          'HoSoBoiThuong'
        )}
        onPdf={() => api.exportCurrentTable(
          'pdf',
          'DANH SÁCH HỒ SƠ BỒI THƯỜNG BẢO HIỂM',
          ['Mã BT', 'Số HĐ / Biển số', 'Sự cố tổn thất', 'GĐV / Gara', 'YC bồi thường', 'Duyệt ròng', 'Trạng thái'],
          (paged.items || []).map(c => [c.code, `${c.policyCode} · ${c.vehiclePlate}`, c.description, `${c.surveyorName || '—'} / ${c.garageName || '—'}`, fmtMoney(c.claimAmount), (c.netApprovedAmount ?? c.assessedAmount) != null ? fmtMoney(c.netApprovedAmount ?? c.assessedAmount) : '—', c.statusText || ''])
        )}
      />

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã BT</th>
                <th>Số HĐ / Khách</th>
                <th>Biển số</th>
                <th>Sự cố tổn thất</th>
                <th>GĐV / Gara</th>
                <th className="right">YC bồi thường</th>
                <th className="right">Duyệt ròng</th>
                <th>Trạng thái</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(c => (
                <tr key={c.id} className="clickable" onClick={() => setSelectedId(c.id)}>
                  <td className="mono"><b>{c.code}</b></td>
                  <td>
                    <span className="mono">{c.policyCode}</span>
                    <div className="muted">{c.customerName}</div>
                  </td>
                  <td className="mono">{c.vehiclePlate}</td>
                  <td style={{ maxWidth: 240 }}>{c.description}</td>
                  <td>
                    <div>{c.surveyorName || '—'}</div>
                    <div className="muted">{c.garageName || '—'}</div>
                  </td>
                  <td className="right tnum">{fmtMoney(c.claimAmount)}</td>
                  <td className="right tnum">
                    <b>{(c.netApprovedAmount ?? c.assessedAmount) != null ? fmtMoney(c.netApprovedAmount ?? c.assessedAmount) : '—'}</b>
                    {c.approvalLevel === 2 && <div className="muted">Cấp L2 (&gt;30tr)</div>}
                  </td>
                  <td><Badge text={c.statusText} css={c.statusCss} /></td>
                  <td onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ gap: 4, flexWrap: 'nowrap' }}>
                      <button type="button" className="btn ghost xs" onClick={e => printAssessment(e, c)}>BB (.pdf)</button>
                      {c.status !== 3 && <button type="button" className="btn ghost xs" onClick={() => setEditing({ ...c, incidentDate: fmtDateInput(c.incidentDate) })}>Sửa</button>}
                      {c.status !== 3 && <button type="button" className="btn danger xs" onClick={() => setConfirmDelete(c)}>Xóa</button>}
                    </div>
                  </td>
                </tr>
              ))}
              {paged.items.length === 0 && <tr><td colSpan={9} className="muted">Chưa có hồ sơ bồi thường nào.</td></tr>}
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

      {selectedId && (
        <ClaimDrawer
          claimId={selectedId}
          notify={notify}
          onClose={() => setSelectedId(null)}
          onChanged={() => load(page, pageSize)}
        />
      )}

      {editing && (
        <EditClaimModal
          claim={editing}
          onClose={() => setEditing(null)}
          onSaved={(msg) => { setEditing(null); notify(true, msg); load(page, pageSize) }}
          onErr={(err) => notify(false, err)}
        />
      )}

      {confirmDelete && (
        <ConfirmModal
          title="Xác nhận xóa Hồ sơ Bồi thường"
          message={`Bạn có chắc muốn xóa hồ sơ ${confirmDelete.code}? (Không áp dụng cho hồ sơ đã chi trả UNC).`}
          onConfirm={doDelete}
          onCancel={() => setConfirmDelete(null)}
        />
      )}
    </>
  )
}

function EditClaimModal({ claim, onClose, onSaved, onErr }) {
  const [f, setF] = useState({
    incidentDate: claim.incidentDate,
    description: claim.description || '',
    claimAmount: claim.claimAmount || 0,
    garageName: claim.garageName || ''
  })
  const save = async () => {
    try {
      const r = await api.updateClaim(claim.id, {
        incidentDate: f.incidentDate,
        description: f.description,
        claimAmount: Number(f.claimAmount),
        garageName: f.garageName
      })
      onSaved(r.data.msg)
    } catch (e) {
      onErr(e.message)
    }
  }
  return (
    <Modal title={`Chỉnh sửa Hồ sơ Bồi thường ${claim.code}`} onClose={onClose}
      foot={<><button type="button" className="btn gray sm" onClick={onClose}>Hủy</button><button type="button" className="btn sm" onClick={save}>Lưu thay đổi</button></>}>
      <div className="form-grid">
        <div><label>Ngày sự cố</label><input type="date" value={f.incidentDate} onChange={e => setF({ ...f, incidentDate: e.target.value })} /></div>
        <div><label>Số tiền yêu cầu (₫)</label><input type="number" value={f.claimAmount} onChange={e => setF({ ...f, claimAmount: e.target.value })} /></div>
        <div><label>Xưởng / Gara</label><input value={f.garageName} onChange={e => setF({ ...f, garageName: e.target.value })} /></div>
        <div style={{ gridColumn: '1 / -1' }}><label>Mô tả tổn thất</label><input value={f.description} onChange={e => setF({ ...f, description: e.target.value })} /></div>
      </div>
    </Modal>
  )
}

export function ClaimDrawer({ claimId, notify, onClose, onChanged }) {
  const [claim, setClaim] = useState(null)
  const [msg, setMsg] = useState(null)

  // Stage 2: Loss Survey
  const [surveyorName, setSurveyorName] = useState('')
  const [garageName, setGarageName] = useState('')
  const [surveyNote, setSurveyNote] = useState('')
  const [photosChecked, setPhotosChecked] = useState(true)

  // Stage 3: Garage Estimate
  const [items, setItems] = useState([
    { itemType: 'Phụ tùng', partName: 'Thay thế phụ tùng cản / đèn chính hãng', quantity: 1, proposedAmount: 0, approvedAmount: 0, depreciationPct: 0, note: '' },
    { itemType: 'Nhân công', partName: 'Nhân công gò sơn & lắp đặt', quantity: 1, proposedAmount: 0, approvedAmount: 0, depreciationPct: 0, note: '' }
  ])
  const [depPct, setDepPct] = useState(0)
  const [faultPct, setFaultPct] = useState(100)
  const [deductible, setDeductible] = useState(500000)
  const [estNote, setEstNote] = useState('')

  // Stage 4: Approval L1 / L2
  const [approveAmt, setApproveAmt] = useState('')
  const [approveNote, setApproveNote] = useState('')
  const [approver, setApprover] = useState('Giám định viên')
  const [approveL2, setApproveL2] = useState(false)

  // Stage 5: Payout
  const [refNo, setRefNo] = useState('')
  const [payeeType, setPayeeType] = useState('Garage')
  const [payeeName, setPayeeName] = useState('')
  const [lienReleased, setLienReleased] = useState(false)
  const [lienReleaseRef, setLienReleaseRef] = useState('')

  // Wave 2-3 Subrogation & Repair Invoice
  const [subStatus, setSubStatus] = useState('None')
  const [subExpected, setSubExpected] = useState(0)
  const [subRecovered, setSubRecovered] = useState(0)
  const [penaltyAmt, setPenaltyAmt] = useState(0)
  const [repairInvoiceNo, setRepairInvoiceNo] = useState('')
  const [subNote, setSubNote] = useState('')

  const load = () => {
    api.claim(claimId).then(r => {
      const c = r.data
      setClaim(c)
      setSurveyorName(c.surveyorName || 'GĐV Nguyễn Hải')
      setGarageName(c.garageName || 'MiniService Cầu Giấy')
      setSurveyNote(c.surveyNote || 'Đủ 6 ảnh hiện trường, số khung VIN & Odo')
      setPhotosChecked(c.photosChecked || false)
      setDepPct(c.depreciationPct || 0)
      setFaultPct(c.faultRatioPct || 100)
      setDeductible(c.deductibleApplied ?? 500000)
      setApproveAmt(String(c.netApprovedAmount ?? c.assessedAmount ?? c.claimAmount))
      setApproveNote(c.assessmentNote || '')
      setRefNo(c.payoutRefNo || '')
      setPayeeType(c.payeeType || 'Garage')
      setPayeeName(c.payeeName || c.garageName || '')
      setSubStatus(c.subrogationStatus || 'None')
      setSubExpected(c.subrogationExpected || 0)
      setSubRecovered(c.subrogationRecovered || 0)
      setPenaltyAmt(c.penaltyDeductionAmount || 0)
      setRepairInvoiceNo(c.repairInvoiceNo || '')
      setSubNote(c.subrogationNote || '')
      if (c.estimateItems && c.estimateItems.length > 0) {
        setItems(c.estimateItems)
      } else {
        const partAmt = Math.round(Number(c.claimAmount || 0) * 0.7)
        const laborAmt = Math.max(0, Number(c.claimAmount || 0) - partAmt)
        setItems([
          { itemType: 'Phụ tùng', partName: 'Thay thế phụ tùng chính hãng', quantity: 1, proposedAmount: partAmt, approvedAmount: partAmt, depreciationPct: 0, note: '' },
          { itemType: 'Nhân công', partName: 'Nhân công gò sơn & căn chỉnh', quantity: 1, proposedAmount: laborAmt, approvedAmount: laborAmt, depreciationPct: 0, note: '' }
        ])
      }
    }).catch(e => notify?.(false, e.message))
  }

  useEffect(() => { load() }, [claimId])

  const previewNet = useMemo(() => {
    const approvedLines = items.reduce((s, it) => s + Number(it.approvedAmount || it.proposedAmount || 0), 0)
    const partsDep = items.reduce((s, it) => {
      const a = Number(it.approvedAmount || it.proposedAmount || 0)
      const dp = Number(it.depreciationPct || (it.itemType === 'Phụ tùng' ? depPct : 0))
      return s + Math.round(a * (dp / 100))
    }, 0)
    const afterDep = Math.max(0, approvedLines - partsDep)
    const afterFault = Math.round(afterDep * (Number(faultPct || 100) / 100))
    return Math.max(0, afterFault - Number(deductible || 0))
  }, [items, depPct, faultPct, deductible])

  const run = async (fn) => {
    try {
      const r = await fn()
      const text = r.data?.msg || 'Thao tác thành công'
      setMsg({ ok: true, text })
      notify?.(true, text)
      load()
      onChanged?.()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
      notify?.(false, e.message)
    }
  }

  const updateLine = (idx, key, val) => {
    setItems(prev => prev.map((it, i) => i === idx ? { ...it, [key]: val } : it))
  }

  const addLine = () => {
    setItems(prev => [...prev, { itemType: 'Phụ tùng', partName: '', quantity: 1, proposedAmount: 0, approvedAmount: 0, depreciationPct: 0, note: '' }])
  }

  const removeLine = (idx) => {
    setItems(prev => prev.filter((_, i) => i !== idx))
  }

  if (!claim) return <Drawer title="Đang tải hồ sơ bồi thường..." onClose={onClose}><span className="muted">Đang tải...</span></Drawer>

  const needsL2 = Number(approveAmt || claim.netApprovedAmount || claim.claimAmount) > 30000000
  const hasBankLock = Boolean(claim.lienholderBank) && payeeType === 'Customer' && !lienReleased

  return (
    <Drawer title={`Hồ sơ bồi thường ${claim.code}`} onClose={onClose}
      foot={<>
        <button type="button" className="btn ghost sm" onClick={() => api.exportClaimGuarantee(claim.id, claim.code).catch(e => setMsg({ ok: false, text: e.message }))}>Thư Bảo lãnh (.pdf)</button>
        <button type="button" className="btn ghost sm" onClick={() => api.exportClaimAssessment(claim.id, claim.code).catch(e => setMsg({ ok: false, text: e.message }))}>Biên bản Giám định (.pdf)</button>
        <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
        {(claim.status === 0 || claim.status === 4 || claim.status === 5) && (
          <button type="button" className="btn danger sm" onClick={() => run(() => api.assessClaim(claim.id, { approve: false, assessedAmount: 0, note: approveNote || 'Không thuộc phạm vi bảo hiểm', by: approver }))}>Từ chối BT</button>
        )}
      </>}>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="row" style={{ marginBottom: 8 }}>
        <Badge text={claim.statusText} css={claim.statusCss} />
        <span className="mono muted">HĐ: {claim.policyCode} · {claim.vehiclePlate}</span>
        {claim.lienholderBank && <Badge text={`Ngân hàng thụ hưởng: ${claim.lienholderBank}`} css="warning" />}
      </div>

      {claim.status !== 2 && <WorkflowStepper steps={CLAIM_STEPS} currentIdx={claimStepIdx(claim.status)} />}

      <div className="dl">
        <div className="dl-item"><span className="k">Khách hàng</span><span className="v">{claim.customerName}</span></div>
        <div className="dl-item"><span className="k">Công ty BH / STBH</span><span className="v">{claim.insurer} ({fmtMoney(claim.sumInsured)})</span></div>
        <div className="dl-item"><span className="k">Số tiền yêu cầu</span><span className="v tnum">{fmtMoney(claim.claimAmount)}</span></div>
        <div className="dl-item"><span className="k">Mức duyệt ròng</span><span className="v tnum"><b>{(claim.netApprovedAmount ?? claim.assessedAmount) != null ? fmtMoney(claim.netApprovedAmount ?? claim.assessedAmount) : 'Chưa chốt'}</b></span></div>
        <div className="dl-item"><span className="k">Ngày sự cố</span><span className="v">{fmtDate(claim.incidentDate)}</span></div>
        <div className="dl-item"><span className="k">GĐV / Gara</span><span className="v">{claim.surveyorName || '—'} · {claim.garageName || '—'}</span></div>
      </div>

      <div className="section-h">Nội dung tổn thất</div>
      <p style={{ marginTop: 4 }}>{claim.description}</p>

      {/* BƯỚC 2: LOSS SURVEY */}
      {(claim.status === 0 || claim.status === 4) && (
        <>
          <div className="section-h">Bước 2: Giám định hiện trường (Loss Survey)</div>
          <div className="form-grid">
            <div><label>Giám định viên *</label><input value={surveyorName} onChange={e => setSurveyorName(e.target.value)} /></div>
            <div><label>Gara sửa chữa tiếp nhận</label><input value={garageName} onChange={e => setGarageName(e.target.value)} /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Ghi chú hiện trường</label><input value={surveyNote} onChange={e => setSurveyNote(e.target.value)} /></div>
          </div>
          <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
            <label className="row" style={{ margin: 0, cursor: 'pointer' }}>
              <input type="checkbox" checked={photosChecked} onChange={e => setPhotosChecked(e.target.checked)} />
              <span>Đã kiểm tra đủ ảnh hiện trường, biển số, số khung VIN &amp; Odo</span>
            </label>
            <button type="button" className="btn sm" onClick={() => run(() => api.surveyClaim(claim.id, { surveyorName, garageName, surveyNote, photosChecked }))}>
              Lưu &amp; Chuyển bước Báo giá Gara
            </button>
          </div>
        </>
      )}

      {/* BƯỚC 3: GARAGE ESTIMATE */}
      {(claim.status === 4 || claim.status === 5) && (
        <>
          <div className="section-h">Bước 3: Bảng kê Báo giá Xưởng (Garage Estimate)</div>
          <div className="table-wrap" style={{ marginBottom: 10 }}>
            <table>
              <thead><tr><th>Nhóm</th><th>Hạng mục</th><th style={{ width: 55 }}>SL</th><th className="right">Đề xuất (₫)</th><th className="right">Duyệt (₫)</th><th></th></tr></thead>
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
                    <td><input value={it.partName} onChange={e => updateLine(idx, 'partName', e.target.value)} placeholder="Tên phụ tùng / hạng mục..." /></td>
                    <td><input type="number" min="1" value={it.quantity} onChange={e => updateLine(idx, 'quantity', Number(e.target.value || 1))} /></td>
                    <td><input type="number" value={it.proposedAmount} onChange={e => updateLine(idx, 'proposedAmount', Number(e.target.value || 0))} /></td>
                    <td><input type="number" value={it.approvedAmount} onChange={e => updateLine(idx, 'approvedAmount', Number(e.target.value || 0))} /></td>
                    <td><button type="button" className="btn ghost xs" onClick={() => removeLine(idx)}>✕</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <button type="button" className="btn ghost xs" onClick={addLine}>+ Thêm dòng báo giá</button>
          </div>
          <div className="form-grid">
            <div><label>Gara thực hiện</label><input value={garageName} onChange={e => setGarageName(e.target.value)} /></div>
            <div><label>% Khấu hao phụ tùng</label><input type="number" min="0" max="80" value={depPct} onChange={e => setDepPct(Number(e.target.value || 0))} /></div>
            <div><label>% Trách nhiệm BH (Lỗi %)</label><input type="number" min="1" max="100" value={faultPct} onChange={e => setFaultPct(Number(e.target.value || 100))} /></div>
            <div><label>Mức khấu trừ hợp đồng (₫)</label><input type="number" min="0" value={deductible} onChange={e => setDeductible(Number(e.target.value || 0))} /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Ghi chú báo giá</label><input value={estNote} onChange={e => setEstNote(e.target.value)} placeholder="VD: Duyệt giá phụ tùng theo báo giá MiniService" /></div>
          </div>
          <div className="flash ok" style={{ marginTop: 10 }}>
            <span>Số tiền duyệt ròng dự kiến: <b>{fmtMoney(previewNet)}</b> · Thẩm quyền: <b>{previewNet > 30000000 ? 'Cấp 2 (> 30tr)' : 'Cấp 1 (<= 30tr)'}</b></span>
            <button type="button" className="btn sm" onClick={() => run(() => api.estimateClaim(claim.id, { garageName, items, depreciationPct: Number(depPct), faultRatioPct: Number(faultPct), deductibleApplied: Number(deductible), note: estNote }))}>
              Chốt Báo giá Gara
            </button>
          </div>
        </>
      )}

      {/* BƯỚC 4: APPROVAL L1 / L2 */}
      {claim.status === 5 && (
        <>
          <div className="section-h">Bước 4: Phê duyệt Bồi thường ({needsL2 ? 'Bắt buộc Cấp 2 > 30 triệu' : 'Thẩm quyền Cấp 1 <= 30 triệu'})</div>
          <div className="form-grid">
            <div><label>Số tiền phê duyệt cuối (₫)</label><input type="number" value={approveAmt} onChange={e => setApproveAmt(e.target.value)} /></div>
            <div><label>Người phê duyệt</label><input value={approver} onChange={e => setApprover(e.target.value)} /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Kết luận phê duyệt</label><input value={approveNote} onChange={e => setApproveNote(e.target.value)} placeholder="Đủ điều kiện bảo lãnh sửa chữa..." /></div>
          </div>
          {needsL2 && (
            <label className="row" style={{ marginTop: 10, color: 'var(--warn)', fontWeight: 600 }}>
              <input type="checkbox" checked={approveL2} onChange={e => setApproveL2(e.target.checked)} />
              <span>Xác nhận Phê duyệt Cấp 2 (Trưởng phòng Bồi thường / Đại diện Hãng BH) cho hồ sơ &gt; 30.000.000 ₫</span>
            </label>
          )}
          <div style={{ marginTop: 10 }}>
            <button type="button" className="btn success sm" onClick={() => run(() => api.assessClaim(claim.id, { approve: true, assessedAmount: Number(approveAmt), note: approveNote || 'Đã duyệt phương án bồi thường', by: approver, approveL2 }))}>
              Phê duyệt Bồi thường
            </button>
          </div>
        </>
      )}

      {/* BƯỚC 5: PAYOUT */}
      {claim.status === 1 && (
        <>
          <div className="section-h">Bước 5: Ủy nhiệm chi &amp; Giải ngân Bồi thường (Payout)</div>
          {claim.lienholderBank && (
            <div className="flash err" style={{ marginBottom: 10 }}>
              <span>Hợp đồng đang thụ hưởng Ngân hàng <b>{claim.lienholderBank}</b>: Chỉ được chi trả trực tiếp cho Gara/Ngân hàng, hoặc phải có Thư giải chấp khi trả cho Chủ xe.</span>
            </div>
          )}
          <div className="form-grid">
            <div>
              <label>Đối tượng nhận tiền</label>
              <select value={payeeType} onChange={e => setPayeeType(e.target.value)}>
                <option value="Garage">Xưởng / Gara sửa chữa (Bảo lãnh)</option>
                <option value="Customer">Chủ xe / Khách hàng</option>
                <option value="Bank">Ngân hàng thụ hưởng</option>
              </select>
            </div>
            <div><label>Tên đơn vị / người nhận</label><input value={payeeName} onChange={e => setPayeeName(e.target.value)} placeholder={claim.garageName || claim.customerName} /></div>
            <div><label>Số chứng từ chuyển khoản (UNC)</label><input value={refNo} onChange={e => setRefNo(e.target.value)} placeholder="VD: UNC-PVI-2603..." /></div>
            {claim.lienholderBank && (
              <div><label>Số công văn giải chấp Bank</label><input value={lienReleaseRef} onChange={e => setLienReleaseRef(e.target.value)} placeholder="VD: CV-GC-2026..." /></div>
            )}
          </div>
          {claim.lienholderBank && payeeType === 'Customer' && (
            <label className="row" style={{ marginTop: 10 }}>
              <input type="checkbox" checked={lienReleased} onChange={e => setLienReleased(e.target.checked)} />
              <span>Đã đối chiếu &amp; lưu Văn bản giải chấp của {claim.lienholderBank}</span>
            </label>
          )}
          <div style={{ marginTop: 10 }}>
            <button type="button" className="btn success sm" disabled={hasBankLock} onClick={() => run(() => api.payoutClaim(claim.id, { refNo, payeeType, payeeName, lienholderReleased: lienReleased, lienholderReleaseRef: lienReleaseRef }))}>
              Xác nhận Chi trả Bồi thường
            </button>
          </div>
        </>
      )}

      {/* BẢNG KÊ ĐÃ LƯU KHI ĐÃ DUYỆT / CHI TRẢ */}
      {claim.status === 3 && (
        <div className="flash ok" style={{ marginTop: 12 }}>
          <span>Đã chi trả UNC <b>{claim.payoutRefNo}</b> cho <b>{claim.payeeName || claim.payeeType}</b> ngày {fmtDate(claim.paidAt)}.</span>
        </div>
      )}

      <div className="section-h">Thế quyền bên thứ 3 (Subrogation) &amp; Hóa đơn GTGT Xưởng</div>
      <div className="form-grid">
        <div>
          <label>Trạng thái thế quyền</label>
          <select value={subStatus} onChange={e => setSubStatus(e.target.value)}>
            <option value="None">Không phát sinh</option>
            <option value="SubrogationPending">Đang đòi bên thứ 3</option>
            <option value="SubrogationRecovered">Đã thu hồi thế quyền</option>
          </select>
        </div>
        <div><label>Số tiền dự kiến đòi (₫)</label><input type="number" value={subExpected} onChange={e => setSubExpected(Number(e.target.value || 0))} /></div>
        <div><label>Đã thu hồi được (₫)</label><input type="number" value={subRecovered} onChange={e => setSubRecovered(Number(e.target.value || 0))} /></div>
        <div><label>Chế tài giảm trừ (₫)</label><input type="number" value={penaltyAmt} onChange={e => setPenaltyAmt(Number(e.target.value || 0))} /></div>
        <div><label>Số Hóa đơn GTGT Gara</label><input value={repairInvoiceNo} onChange={e => setRepairInvoiceNo(e.target.value)} placeholder="HDGT-..." /></div>
        <div><label>Ghi chú thế quyền</label><input value={subNote} onChange={e => setSubNote(e.target.value)} placeholder="Biên bản CSGT / Hãng đối tác..." /></div>
      </div>
      <div style={{ marginTop: 10 }}>
        <button type="button" className="btn ghost sm" onClick={() => run(() => api.subrogationClaim(claim.id, { subrogationStatus: subStatus, subrogationExpected: Number(subExpected), subrogationRecovered: Number(subRecovered), penaltyDeductionAmount: Number(penaltyAmt), repairInvoiceNo, subrogationNote: subNote }))}>
          Cập nhật Thế quyền &amp; Hóa đơn Xưởng
        </button>
      </div>
    </Drawer>
  )
}
