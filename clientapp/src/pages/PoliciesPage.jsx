import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney, STATUS } from '../api'
import { Icon } from '../components/EnterprisePrimitives'
import { Pagination } from '../components/Pagination'
import { Badge, ConfirmModal, ExportToolbar } from '../components/UiShared'

export function PoliciesPage({ notify }) {
  const nav = useNavigate()
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [status, setStatus] = useState('')
  const [category, setCategory] = useState('all')
  const [q, setQ] = useState('')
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
    try { await api.previewPolicyCertificate(p.id, p.code) }
    catch (err) { notify(false, err.message) }
  }

  return (
    <>
      <div className="filter-bar">
        <div className="f-item">
          <label>Tìm số HĐ / Khách hàng / Biển số</label>
          <input
            placeholder="VD: 30A-123.45, Nguyễn Văn An..."
            value={q}
            onChange={e => setQ(e.target.value)}
            onKeyDown={e => e.key === 'Enter' && search()}
          />
        </div>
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
        <button type="button" className="btn sm" onClick={() => nav('/policies/new')}>+ Cấp đơn mới</button>
      </div>

      <ExportToolbar
        title="Quản lý Hợp đồng Bảo hiểm & Thu phí"
        subtitle="Quy tắc Anti-Bypass UW: Bắt buộc Duyệt Thẩm định (UW Approved) trước khi kích hoạt · Bấm dòng để mở không gian Full-Page 6 Tab"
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
          <table data-no-row-detail="true">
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
                <tr
                  key={p.id}
                  className="clickable"
                  onClick={() => nav(`/policies/${p.id}`)}
                  onDoubleClick={() => { window.getSelection?.()?.removeAllRanges(); nav(`/policies/${p.id}`) }}
                >
                  <td className="mono">
                    <button
                      type="button"
                      className="code-link"
                      onClick={e => { e.stopPropagation(); nav(`/policies/${p.id}`) }}
                    >
                      {p.code}
                    </button>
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
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/policies/${p.id}`)}>Xem chi tiết</button>
                      <button type="button" className="btn ghost xs" onClick={e => printCert(e, p)} title="Xem trước & In Giấy chứng nhận A4">GCN (.pdf)</button>
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/policies/${p.id}?edit=1`)}>Sửa</button>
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
