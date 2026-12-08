import React, { useEffect, useState } from 'react'
import { api, fmtDate, fmtMoney } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ConfirmModal, ExportToolbar, Modal } from '../components/UiShared'
import { VinaConsentCheckbox, submitVinaConsent } from '../vinacore-ui/components/VinaConsentCheckbox.jsx'

export function OrgsPage({ notify, onOrgSwitched }) {
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [q, setQ] = useState('')
  const [createForm, setCreateForm] = useState({ name: '', code: '', taxCode: '', address: '' })
  const [consentTier1, setConsentTier1] = useState(false)
  const [consentTier2, setConsentTier2] = useState(true)
  const [consentErr, setConsentErr] = useState(false)
  const [editing, setEditing] = useState(null)
  const [confirmDelete, setConfirmDelete] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.orgs({ q, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const create = async () => {
    if (!createForm.name.trim()) return notify(false, 'Cần nhập tên tổ chức / chi nhánh.')
    if (!consentTier1) {
      setConsentErr(true)
      return notify(false, 'Bạn cần tích xác nhận đồng ý Mức 1 (NĐ 13/2023/NĐ-CP) trước khi đăng ký.')
    }
    try {
      const r = await api.registerOrg(createForm)
      await submitVinaConsent('', {
        userId: String(r.data.orgId || createForm.code || createForm.name),
        email: `${(createForm.code || createForm.name).toLowerCase().replace(/[^a-z0-9]/g, '') || 'branch'}@miniinsurance.vn`,
        fullName: createForm.name.trim(),
        role: 'Tư vấn BH',
        systemCode: 'MiniInsurance',
        consentProfileAndLogin: consentTier1,
        consentPreferencesAndAiHistory: consentTier2
      }).catch(() => {})
      await api.switchOrg(r.data.apiKey)
      setCreateForm({ name: '', code: '', taxCode: '', address: '' })
      notify(true, `Đã tạo và chuyển sang tổ chức "${r.data.name}".`)
      onOrgSwitched?.()
      load(1, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const doSwitch = async (org) => {
    try {
      await api.switchOrg(org.apiKey)
      notify(true, `Đang làm việc tại: ${org.name}`)
      onOrgSwitched?.()
      load(page, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const saveEdit = async () => {
    try {
      const r = await api.updateOrg(editing.id, {
        name: editing.name,
        code: editing.code,
        taxCode: editing.taxCode,
        address: editing.address,
        claimApprovalLimitL1: Number(editing.claimApprovalLimitL1 || 30000000),
        isActive: editing.isActive
      })
      setEditing(null)
      notify(true, r.data.msg)
      onOrgSwitched?.()
      load(page, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const doDelete = async () => {
    try {
      const r = await api.deleteOrg(confirmDelete.id)
      setConfirmDelete(null)
      notify(true, r.data.msg)
      onOrgSwitched?.()
      load(page, pageSize)
    } catch (e) {
      setConfirmDelete(null)
      notify(false, e.message)
    }
  }

  return (
    <>
      <div className="card">
        <div className="card-header"><h3 className="card-title">Đăng ký Tổ chức / Chi nhánh Đại lý mới (Multi-Tenant)</h3></div>
        <div className="form-grid">
          <div><label>Tên chi nhánh / Đại lý *</label><input value={createForm.name} onChange={e => setCreateForm({ ...createForm, name: e.target.value })} placeholder="VD: Chi nhánh Bảo hiểm Miền Nam" /></div>
          <div><label>Mã chi nhánh</label><input value={createForm.code} onChange={e => setCreateForm({ ...createForm, code: e.target.value })} placeholder="HCM-01" /></div>
          <div><label>Mã số thuế</label><input value={createForm.taxCode} onChange={e => setCreateForm({ ...createForm, taxCode: e.target.value })} /></div>
          <div><label>Địa chỉ</label><input value={createForm.address} onChange={e => setCreateForm({ ...createForm, address: e.target.value })} /></div>
        </div>
        <div style={{ marginTop: 12 }}>
          <VinaConsentCheckbox
            consentProfileAndLogin={consentTier1}
            consentPreferencesAndAiHistory={consentTier2}
            onChangeTier1={(v) => { setConsentTier1(v); if (v) setConsentErr(false) }}
            onChangeTier2={setConsentTier2}
            showError={consentErr}
          />
        </div>
        <div style={{ marginTop: 12 }}>
          <button type="button" className="btn sm" disabled={!consentTier1} onClick={create}>+ Tạo Tổ chức &amp; Chuyển sang làm việc</button>
        </div>
      </div>

      <ExportToolbar
        title="Danh sách Tổ chức &amp; Chuyển đổi Tenant (X-Api-Key / Cookie)"
        subtitle="Mỗi tổ chức có dữ liệu Hợp đồng, Bồi thường & Đối tác độc lập"
        onNotify={notify}
        onExcel={() => api.exportOrgsXlsx()}
        onPdf={() => api.exportOrgsPdf()}
      >
        <input style={{ width: 220 }} placeholder="Tìm tên / mã / ApiKey..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} />
        <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}>Tìm</button>
      </ExportToolbar>

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã</th>
                <th>Tên Tổ chức / Chi nhánh</th>
                <th>MST &amp; Địa chỉ</th>
                <th>ApiKey (X-Api-Key)</th>
                <th className="right">Hạn mức duyệt BT L1</th>
                <th>Ngày tạo</th>
                <th>Trạng thái</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(o => (
                <tr key={o.id}>
                  <td className="mono"><b>{o.code || '—'}</b></td>
                  <td>
                    <b>{o.name}</b>
                    {o.isDefault && <span className="badge info" style={{ marginLeft: 6 }}>Mặc định</span>}
                  </td>
                  <td><div>{o.taxCode || '—'}</div><div className="muted">{o.address || '—'}</div></td>
                  <td className="mono">{o.apiKey}</td>
                  <td className="right tnum">{fmtMoney(o.claimApprovalLimitL1)}</td>
                  <td>{fmtDate(o.createdAt)}</td>
                  <td>{o.isCurrent ? <Badge text="Đang chọn" css="success" /> : <Badge text={o.isActive ? 'Sẵn sàng' : 'Tạm ngưng'} css={o.isActive ? 'secondary' : 'danger'} />}</td>
                  <td>
                    <div className="row" style={{ gap: 5 }}>
                      {!o.isCurrent && <button type="button" className="btn xs" onClick={() => doSwitch(o)}>Chuyển sang</button>}
                      <button type="button" className="btn ghost xs" onClick={() => setEditing({ ...o })}>Sửa</button>
                      {!o.isDefault && <button type="button" className="btn danger xs" onClick={() => setConfirmDelete(o)}>Xóa</button>}
                    </div>
                  </td>
                </tr>
              ))}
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
        <Modal title={`Chỉnh sửa Tổ chức: ${editing.name}`} onClose={() => setEditing(null)}
          foot={<>
            <button type="button" className="btn gray sm" onClick={() => setEditing(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveEdit}>Lưu thay đổi</button>
          </>}>
          <div className="form-grid">
            <div><label>Tên tổ chức *</label><input value={editing.name} onChange={e => setEditing({ ...editing, name: e.target.value })} /></div>
            <div><label>Mã chi nhánh</label><input value={editing.code || ''} onChange={e => setEditing({ ...editing, code: e.target.value })} /></div>
            <div><label>Mã số thuế</label><input value={editing.taxCode || ''} onChange={e => setEditing({ ...editing, taxCode: e.target.value })} /></div>
            <div><label>Hạn mức duyệt L1 (₫)</label><input type="number" value={editing.claimApprovalLimitL1} onChange={e => setEditing({ ...editing, claimApprovalLimitL1: e.target.value })} /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Địa chỉ</label><input value={editing.address || ''} onChange={e => setEditing({ ...editing, address: e.target.value })} /></div>
          </div>
          <label className="row" style={{ marginTop: 10 }}>
            <input type="checkbox" checked={editing.isActive} onChange={e => setEditing({ ...editing, isActive: e.target.checked })} />
            <span>Tổ chức đang hoạt động</span>
          </label>
        </Modal>
      )}

      {confirmDelete && (
        <ConfirmModal
          title="Xác nhận xóa Tổ chức"
          message={`Bạn có chắc muốn xóa tổ chức "${confirmDelete.name}"?`}
          onConfirm={doDelete}
          onCancel={() => setConfirmDelete(null)}
        />
      )}
    </>
  )
}
