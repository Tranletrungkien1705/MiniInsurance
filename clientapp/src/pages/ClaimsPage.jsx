import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, CLAIM_STATUS_OPTIONS, fmtMoney } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ConfirmModal, ExportToolbar } from '../components/UiShared'

export function ClaimsPage({ notify }) {
  const nav = useNavigate()
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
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
    try { await api.previewClaimAssessment(c.id, c.code) }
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
        <div className="f-item">
          <label>Tìm mã BT / Hợp đồng / Biển số</label>
          <input
            value={q}
            onChange={e => setQ(e.target.value)}
            onKeyDown={e => e.key === 'Enter' && search()}
            placeholder="VD: BT-2603..., 30A..."
          />
        </div>
        <div className="f-item" style={{ maxWidth: 200 }}>
          <label>Trạng thái bồi thường</label>
          <select value={status} onChange={e => { setPage(1); setStatus(e.target.value) }}>
            <option value="">Tất cả</option>
            {CLAIM_STATUS_OPTIONS.map(o => <option key={o.value} value={o.value}>{o.label}</option>)}
          </select>
        </div>
        <button type="button" className="btn ghost sm" onClick={search}>Lọc hồ sơ</button>
        <button type="button" className="btn sm" onClick={() => nav('/claims/new')}>+ Khai báo FNOL</button>
      </div>

      <ExportToolbar
        title="Quy trình Bồi thường 5 bước: FNOL → Giám định → Báo giá Gara → Duyệt L1/L2 → Chi trả UNC"
        subtitle="Tự động kiểm soát hạn mức L1 (<= 30tr) / L2 (> 30tr) và Khóa Giải chấp Ngân hàng · Bấm dòng để mở Không gian 5 Tab"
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
          <table data-no-row-detail="true">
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
                <tr
                  key={c.id}
                  className="clickable"
                  onClick={() => nav(`/claims/${c.id}`)}
                  onDoubleClick={() => { window.getSelection?.()?.removeAllRanges(); nav(`/claims/${c.id}`) }}
                >
                  <td className="mono">
                    <button
                      type="button"
                      className="code-link"
                      onClick={e => { e.stopPropagation(); nav(`/claims/${c.id}`) }}
                    >
                      {c.code}
                    </button>
                  </td>
                  <td>
                    <button
                      type="button"
                      className="code-link"
                      style={{ fontWeight: 600 }}
                      onClick={e => { e.stopPropagation(); nav(`/policies/${c.policyId}`) }}
                    >
                      {c.policyCode}
                    </button>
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
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/claims/${c.id}`)}>Xem chi tiết</button>
                      <button type="button" className="btn ghost xs" onClick={e => printAssessment(e, c)}>BB (.pdf)</button>
                      {c.status !== 3 && <button type="button" className="btn ghost xs" onClick={() => nav(`/claims/${c.id}?tab=fnol&edit=1`)}>Sửa</button>}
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
