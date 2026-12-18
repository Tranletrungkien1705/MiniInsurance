import React, { useEffect, useState } from 'react'
import { api } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ConfirmModal, ExportToolbar, Modal } from '../components/UiShared'

function buildInsurerSvgDataUrl(code = '', name = '') {
  const c = String(code || 'BH').slice(0, 8).replace(/[<>&"']/g, '')
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 80 48"><rect width="80" height="48" rx="8" fill="#eff6ff" stroke="#1d4ed8" stroke-opacity="0.35"/><text x="40" y="29" text-anchor="middle" font-family="Segoe UI,Arial,sans-serif" font-size="14" font-weight="800" fill="#1e3a8a">${c}</text></svg>`
  return `data:image/svg+xml;utf8,${encodeURIComponent(svg)}`
}

export function InsurersPage({ notify }) {
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [q, setQ] = useState('')
  const [f, setF] = useState({ code: '', name: '', taxCode: '', hotline: '', claimsHotline: '', commissionRatePct: 15, isDefault: false, isActive: true })
  const [editing, setEditing] = useState(null)
  const [confirmDelete, setConfirmDelete] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.insurers({ q, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const add = async () => {
    if (!f.name.trim()) return notify(false, 'Cần nhập tên công ty bảo hiểm.')
    try {
      await api.createInsurer({ ...f, commissionRatePct: f.commissionRatePct === '' || f.commissionRatePct == null ? 15 : Number(f.commissionRatePct) })
      setF({ code: '', name: '', taxCode: '', hotline: '', claimsHotline: '', commissionRatePct: 15, isDefault: false, isActive: true })
      notify(true, 'Đã thêm công ty bảo hiểm đối tác.')
      load(1, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const saveEdit = async () => {
    try {
      const r = await api.updateInsurer(editing.id, {
        ...editing,
        commissionRatePct: editing.commissionRatePct === '' || editing.commissionRatePct == null ? 15 : Number(editing.commissionRatePct)
      })
      setEditing(null)
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const doDelete = async () => {
    try {
      const r = await api.deleteInsurer(confirmDelete.id)
      setConfirmDelete(null)
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (e) {
      setConfirmDelete(null)
      notify(false, e.message)
    }
  }

  return (
    <>
      <div className="card">
        <div className="card-header">
          <h3 className="card-title">Thêm đối tác Công ty Bảo hiểm (Master Data)</h3>
          <span className="muted">Trần hoa hồng theo Thông tư 67/2023/TT-BTC: tối đa 20%</span>
        </div>
        <div className="form-grid">
          <div><label>Mã viết tắt</label><input value={f.code} onChange={e => setF({ ...f, code: e.target.value })} placeholder="PVI, MIC..." /></div>
          <div><label>Tên công ty bảo hiểm *</label><input value={f.name} onChange={e => setF({ ...f, name: e.target.value })} /></div>
          <div><label>Mã số thuế</label><input value={f.taxCode} onChange={e => setF({ ...f, taxCode: e.target.value })} placeholder="010..." /></div>
          <div><label>Hotline cứu hộ</label><input value={f.hotline} onChange={e => setF({ ...f, hotline: e.target.value })} placeholder="1900..." /></div>
          <div><label>Hotline bồi thường</label><input value={f.claimsHotline} onChange={e => setF({ ...f, claimsHotline: e.target.value })} placeholder="1800..." /></div>
          <div><label>Hoa hồng đại lý (%)</label><input type="number" step="0.5" min="0" max="20" value={f.commissionRatePct} onChange={e => setF({ ...f, commissionRatePct: e.target.value })} /></div>
        </div>
        <div className="row" style={{ justifyContent: 'space-between', marginTop: 12 }}>
          <div className="row">
            <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={f.isDefault} onChange={e => setF({ ...f, isDefault: e.target.checked })} /><span>Hãng mặc định cho Auto-Policy Showroom</span></label>
            <label className="row" style={{ margin: 0, cursor: 'pointer' }}><input type="checkbox" checked={f.isActive} onChange={e => setF({ ...f, isActive: e.target.checked })} /><span>Đang hoạt động</span></label>
          </div>
          <button type="button" className="btn sm" onClick={add}>+ Thêm đối tác</button>
        </div>
      </div>

      <ExportToolbar
        title="Danh mục Công ty Bảo hiểm Liên kết"
        onNotify={notify}
        onExcel={() => api.exportInsurersXlsx({ q })}
        onPdf={() => api.exportInsurersPdf({ q })}
      >
        <input style={{ width: 220 }} placeholder="Tìm mã / tên / MST..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}>Tìm</button>
      </ExportToolbar>

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã</th>
                <th>Tên Công ty Bảo hiểm</th>
                <th>Mã số thuế</th>
                <th>Hotline cứu hộ</th>
                <th>Hotline Bồi thường</th>
                <th className="right">Hoa hồng (%)</th>
                <th className="right">Số HĐ</th>
                <th>Mặc định</th>
                <th>Trạng thái</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(i => (
                <tr key={i.id}>
                  <td className="mono">
                    <div className="row" style={{ gap: 8, alignItems: 'center' }}>
                      <img src={buildInsurerSvgDataUrl(i.code, i.name)} alt={i.code} style={{ width: 42, height: 26, borderRadius: 5, border: '1px solid var(--border)', display: 'block', flexShrink: 0 }} />
                      <b>{i.code}</b>
                    </div>
                  </td>
                  <td><b>{i.name}</b></td>
                  <td className="mono">{i.taxCode || '—'}</td>
                  <td className="mono">{i.hotline || '—'}</td>
                  <td className="mono">{i.claimsHotline || '—'}</td>
                  <td className="right tnum"><b>{i.commissionRatePct}%</b></td>
                  <td className="right tnum">{i.policyCount}</td>
                  <td>{i.isDefault ? <Badge text="Mặc định" css="primary" /> : '—'}</td>
                  <td><Badge text={i.isActive ? 'Hoạt động' : 'Tạm ngưng'} css={i.isActive ? 'success' : 'secondary'} /></td>
                  <td>
                    <div className="row" style={{ gap: 4 }}>
                      <button type="button" className="btn ghost xs" onClick={() => setEditing({ ...i })}>Sửa</button>
                      <button type="button" className="btn danger xs" onClick={() => setConfirmDelete(i)}>Xóa</button>
                    </div>
                  </td>
                </tr>
              ))}
              {paged.items.length === 0 && <tr><td colSpan={10} className="muted">Chưa có đối tác bảo hiểm.</td></tr>}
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

      {editing && (
        <Modal title={`Chỉnh sửa Đối tác ${editing.code} — ${editing.name}`} onClose={() => setEditing(null)}
          foot={<><button type="button" className="btn gray sm" onClick={() => setEditing(null)}>Hủy</button><button type="button" className="btn sm" onClick={saveEdit}>Lưu thay đổi</button></>}>
          <div className="form-grid">
            <div><label>Mã đối tác *</label><input value={editing.code} onChange={e => setEditing({ ...editing, code: e.target.value })} /></div>
            <div><label>Tên Công ty Bảo hiểm *</label><input value={editing.name} onChange={e => setEditing({ ...editing, name: e.target.value })} /></div>
            <div><label>Mã số thuế</label><input value={editing.taxCode || ''} onChange={e => setEditing({ ...editing, taxCode: e.target.value })} /></div>
            <div><label>Hotline cứu hộ</label><input value={editing.hotline || ''} onChange={e => setEditing({ ...editing, hotline: e.target.value })} /></div>
            <div><label>Hotline bồi thường</label><input value={editing.claimsHotline || ''} onChange={e => setEditing({ ...editing, claimsHotline: e.target.value })} /></div>
            <div><label>Hoa hồng (% &lt;= 20%)</label><input type="number" step="0.5" min="0" max="20" value={editing.commissionRatePct} onChange={e => setEditing({ ...editing, commissionRatePct: e.target.value })} /></div>
          </div>
          <div className="row" style={{ marginTop: 12 }}>
            <label className="row" style={{ margin: 0 }}><input type="checkbox" checked={editing.isDefault} onChange={e => setEditing({ ...editing, isDefault: e.target.checked })} /><span>Hãng mặc định Auto-Policy</span></label>
            <label className="row" style={{ margin: 0 }}><input type="checkbox" checked={editing.isActive} onChange={e => setEditing({ ...editing, isActive: e.target.checked })} /><span>Đang hoạt động</span></label>
          </div>
        </Modal>
      )}

      {confirmDelete && (
        <ConfirmModal
          title="Xác nhận xóa Đối tác Bảo hiểm"
          message={`Bạn có chắc muốn xóa đối tác "${confirmDelete.name}"?`}
          onConfirm={doDelete}
          onCancel={() => setConfirmDelete(null)}
        />
      )}
    </>
  )
}
