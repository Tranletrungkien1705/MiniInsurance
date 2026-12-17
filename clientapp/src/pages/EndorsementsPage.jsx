import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ExportToolbar, Modal } from '../components/UiShared'

export function EndorsementsPage({ notify }) {
  const nav = useNavigate()
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [q, setQ] = useState('')
  const [status, setStatus] = useState('')
  const [policies, setPolicies] = useState([])
  const [createOpen, setCreateOpen] = useState(false)
  const [f, setF] = useState({ policyId: '', endorsementType: 'PlateNumberUpdate', effectiveDate: new Date().toISOString().slice(0, 10), newPlate: '', newCustomerName: '', newSumInsured: '', newLienholderBank: '', note: '' })

  const load = (p = page, ps = pageSize) => {
    api.endorsements({ q, status, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => {
    api.policies({ page: 1, pageSize: 50 }).then(r => {
      const list = r.data.items || []
      setPolicies(list)
      if (list[0]) setF(s => ({ ...s, policyId: s.policyId || list[0].id }))
    }).catch(() => {})
  }, [])

  useEffect(() => { load(page, pageSize) }, [status, page, pageSize])

  const submitCreate = async () => {
    if (!f.policyId) return notify(false, 'Cần chọn hợp đồng.')
    try {
      const r = await api.createEndorsement(Number(f.policyId), {
        endorsementType: f.endorsementType,
        effectiveDate: f.effectiveDate || null,
        newPlate: f.newPlate || null,
        newCustomerName: f.newCustomerName || null,
        newSumInsured: f.newSumInsured ? Number(f.newSumInsured) : null,
        newLienholderBank: f.newLienholderBank,
        note: f.note
      })
      setCreateOpen(false)
      notify(true, r.data.msg)
      load(1, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const approve = async (item, ok) => {
    try {
      const r = await api.approveEndorsement(item.id, { approve: ok, by: 'Thẩm định viên (UW)' })
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  return (
    <>
      <div className="filter-bar">
        <div className="f-item"><label>Tìm mã SĐBS / nội dung sửa đổi</label><input value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} placeholder="VD: SDBS-2603..." /></div>
        <div className="f-item" style={{ maxWidth: 190 }}>
          <label>Trạng thái</label>
          <select value={status} onChange={e => { setPage(1); setStatus(e.target.value) }}>
            <option value="">Tất cả</option>
            <option value="PendingUW">Chờ duyệt SĐBS</option>
            <option value="Issued">Đã phát hành</option>
            <option value="Approved">Đã duyệt</option>
            <option value="Rejected">Từ chối</option>
          </select>
        </div>
        <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}>Lọc</button>
        <button type="button" className="btn ghost sm" onClick={() => nav('/renewals')}>Hàng đợi Tái tục T-30 →</button>
        <button type="button" className="btn sm" onClick={() => setCreateOpen(true)}>+ Tạo Phụ lục SĐBS</button>
      </div>

      <ExportToolbar
        title="Quản lý Sửa đổi Bổ sung Hợp đồng (Endorsements / SĐBS)"
        subtitle="Đổi biển số xe mới, sang tên chủ xe, điều chỉnh STBH (+/- pro-rata) & Ngân hàng thụ hưởng"
        onNotify={notify}
        onExcel={() => api.exportCurrentTable(
          'xlsx',
          'Danh sách Phụ lục Sửa đổi Bổ sung Hợp đồng (SĐBS)',
          ['Mã SĐBS', 'Số HĐ', 'Khách hàng', 'Biển số', 'Loại sửa đổi', 'Trước SĐBS', 'Sau SĐBS', 'Phí chênh lệch', 'Hiệu lực', 'Trạng thái'],
          (paged.items || []).map(e => [e.code, e.policyCode, e.customerName, e.vehiclePlate, e.endorsementType, e.beforeSummary, e.afterSummary, Number(e.deltaPremium || 0), fmtDate(e.effectiveDate), e.status]),
          'PhuLucSDBS'
        )}
        onPdf={() => api.exportCurrentTable(
          'pdf',
          'DANH SÁCH PHỤ LỤC SỬA ĐỔI BỔ SUNG HỢP ĐỒNG (SĐBS)',
          ['Mã SĐBS', 'Hợp đồng', 'Khách hàng', 'Loại sửa đổi', 'Sau SĐBS', 'Phí chênh', 'Hiệu lực', 'Trạng thái'],
          (paged.items || []).map(e => [e.code, `${e.policyCode} (${e.vehiclePlate})`, e.customerName, e.endorsementType, e.afterSummary, fmtMoney(e.deltaPremium), fmtDate(e.effectiveDate), e.status])
        )}
      />

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>Mã SĐBS</th>
                <th>Hợp đồng / Chủ xe</th>
                <th>Loại sửa đổi</th>
                <th>Trước SĐBS</th>
                <th>Sau SĐBS</th>
                <th className="right">Phí chênh lệch</th>
                <th>Hiệu lực</th>
                <th>Trạng thái</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(e => (
                <tr
                  key={e.id}
                  className="clickable"
                  onClick={() => nav(`/endorsements/${e.id}`, { state: { endorsement: e } })}
                  onDoubleClick={() => { window.getSelection?.()?.removeAllRanges(); nav(`/endorsements/${e.id}`, { state: { endorsement: e } }) }}
                >
                  <td className="mono">
                    <button
                      type="button"
                      className="code-link"
                      onClick={ev => { ev.stopPropagation(); nav(`/endorsements/${e.id}`, { state: { endorsement: e } }) }}
                    >
                      {e.code}
                    </button>
                  </td>
                  <td>
                    <button
                      type="button"
                      className="code-link"
                      onClick={ev => { ev.stopPropagation(); nav(`/policies/${e.policyId}`) }}
                    >
                      {e.policyCode}
                    </button>
                    <div className="muted">{e.customerName} · {e.vehiclePlate}</div>
                  </td>
                  <td>{e.endorsementType}</td>
                  <td>{e.beforeSummary}</td>
                  <td><b>{e.afterSummary}</b></td>
                  <td className="right tnum">{fmtMoney(e.deltaPremium)}</td>
                  <td>{fmtDate(e.effectiveDate)}</td>
                  <td><Badge text={e.status} css={e.status === 'Issued' || e.status === 'Approved' ? 'success' : e.status === 'Rejected' ? 'danger' : 'warning'} /></td>
                  <td onClick={ev => ev.stopPropagation()}>
                    <div className="row" style={{ gap: 4, flexWrap: 'nowrap' }}>
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/endorsements/${e.id}`, { state: { endorsement: e } })}>Chi tiết</button>
                      {e.status === 'PendingUW' && (
                        <>
                          <button type="button" className="btn success xs" onClick={() => approve(e, true)}>Duyệt</button>
                          <button type="button" className="btn danger xs" onClick={() => approve(e, false)}>Từ chối</button>
                        </>
                      )}
                      <button type="button" className="btn ghost xs" onClick={() => api.exportEndorsementPdf(e.id, e.code).catch(err => notify(false, err.message))}>Phụ lục PDF</button>
                    </div>
                  </td>
                </tr>
              ))}
              {paged.items.length === 0 && <tr><td colSpan={9} className="muted">Chưa có phụ lục SĐBS nào.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination page={paged.page} pageSize={paged.pageSize} total={paged.total} totalPages={paged.totalPages} onPageChange={setPage} onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>

      {createOpen && (
        <Modal title="Lập Phụ lục Sửa đổi Bổ sung (SĐBS)" onClose={() => setCreateOpen(false)}
          foot={<><button type="button" className="btn gray sm" onClick={() => setCreateOpen(false)}>Hủy</button><button type="button" className="btn sm" onClick={submitCreate}>Lưu Phụ lục SĐBS</button></>}>
          <div className="form-grid">
            <div style={{ gridColumn: '1 / -1' }}>
              <label>Hợp đồng gốc *</label>
              <select value={f.policyId} onChange={e => setF({ ...f, policyId: e.target.value })}>
                {policies.length === 0 && <option value="">-- Chưa có hợp đồng bảo hiểm --</option>}
                {policies.map(p => <option key={p.id} value={p.id}>{p.code} — {p.customerName} ({p.vehiclePlate})</option>)}
              </select>
            </div>
            <div>
              <label>Loại sửa đổi bổ sung</label>
              <select value={f.endorsementType} onChange={e => setF({ ...f, endorsementType: e.target.value })}>
                <option value="PlateNumberUpdate">Cập nhật Biển số chính thức</option>
                <option value="OwnershipTransfer">Sang tên đổi chủ sở hữu</option>
                <option value="SumInsuredOrRiderChange">Điều chỉnh STBH / ĐKBS</option>
                <option value="LienholderUpdate">Bổ sung / Giải chấp Ngân hàng</option>
              </select>
            </div>
            <div><label>Ngày hiệu lực SĐBS</label><input type="date" value={f.effectiveDate} onChange={e => setF({ ...f, effectiveDate: e.target.value })} /></div>
            {f.endorsementType === 'PlateNumberUpdate' && <div><label>Biển số mới *</label><input value={f.newPlate} onChange={e => setF({ ...f, newPlate: e.target.value })} placeholder="30K-999.88" /></div>}
            {f.endorsementType === 'OwnershipTransfer' && <div><label>Chủ xe mới *</label><input value={f.newCustomerName} onChange={e => setF({ ...f, newCustomerName: e.target.value })} /></div>}
            {f.endorsementType === 'SumInsuredOrRiderChange' && <div><label>STBH mới (₫)</label><input type="number" value={f.newSumInsured} onChange={e => setF({ ...f, newSumInsured: e.target.value })} /></div>}
            {f.endorsementType === 'LienholderUpdate' && <div><label>Ngân hàng thụ hưởng (để trống = giải chấp)</label><input value={f.newLienholderBank} onChange={e => setF({ ...f, newLienholderBank: e.target.value })} /></div>}
            <div style={{ gridColumn: '1 / -1' }}><label>Ghi chú / Lý do</label><input value={f.note} onChange={e => setF({ ...f, note: e.target.value })} /></div>
          </div>
        </Modal>
      )}
    </>
  )
}
