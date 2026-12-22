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
  const emptyForm = { name: '', code: '', taxCode: '', address: '', claimApprovalLimitL1: '', autoUwMaxSumInsured: '', renewalLeadDays: '' }
  const [createForm, setCreateForm] = useState(emptyForm)
  const [consentTier1, setConsentTier1] = useState(false)
  const [consentTier2, setConsentTier2] = useState(true)
  const [consentErr, setConsentErr] = useState(false)
  const [session, setSession] = useState(null)
  const [consentSaved, setConsentSaved] = useState(false)
  const [editing, setEditing] = useState(null)
  const [confirmDelete, setConfirmDelete] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.orgs({ q, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  // Phiên MiniSSO hiện tại + trạng thái consent đã lưu (không bịa danh tính).
  useEffect(() => {
    let alive = true
    fetch('/api/auth/session', { credentials: 'include' })
      .then(r => (r.ok ? r.json() : null))
      .then(s => {
        if (!alive || !s) return
        setSession(s)
        if (!s.authenticated) return
        return fetch('/api/v1/consent/me', { credentials: 'include' })
          .then(r => (r.ok ? r.json() : null))
          .then(c => {
            if (!alive || !c) return
            if (c.hasAcceptedTier1 && !c.isRevoked) {
              setConsentSaved(true)
              setConsentTier1(true)
              setConsentTier2(!!c.hasAcceptedTier2)
            }
          })
      })
      .catch(() => {})
    return () => { alive = false }
  }, [])

  const create = async () => {
    if (!createForm.name.trim()) return notify(false, 'Cần nhập tên tổ chức / chi nhánh.')
    if (!session?.authenticated || !session.email) {
      return notify(false, 'Cần đăng nhập MiniSSO để ghi nhận đồng thuận trước khi đăng ký tổ chức.')
    }
    if (!consentSaved && !consentTier1) {
      setConsentErr(true)
      return notify(false, 'Bạn cần tích xác nhận đồng ý Mức 1 (NĐ 13/2023/NĐ-CP) trước khi đăng ký.')
    }
    try {
      if (!consentSaved) {
        // Ghi consent TRƯỚC khi tạo tổ chức; lỗi thì dừng, không báo thành công.
        await submitVinaConsent('', {
          userId: session.userId || undefined,
          email: session.email,
          fullName: session.name || session.email,
          role: Array.isArray(session.roles) && session.roles.length ? session.roles[0] : undefined,
          systemCode: 'MiniInsurance',
          consentProfileAndLogin: consentTier1,
          consentPreferencesAndAiHistory: consentTier2
        })
        setConsentSaved(true)
      }
      const num = v => (v === '' || v == null ? undefined : Number(v))
      const r = await api.registerOrg({
        ...createForm,
        claimApprovalLimitL1: num(createForm.claimApprovalLimitL1),
        autoUwMaxSumInsured: num(createForm.autoUwMaxSumInsured),
        renewalLeadDays: num(createForm.renewalLeadDays)
      })
      await api.switchOrg({ apiKey: r.data.apiKey })
      setCreateForm(emptyForm)
      notify(true, `Đã tạo và chuyển sang tổ chức "${r.data.name}".`)
      onOrgSwitched?.()
      load(1, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const isAdmin = Array.isArray(session?.roles) && session.roles.some(r => /admin/i.test(String(r)))
  const maskKey = k => (k && k.length > 8 ? `${k.slice(0, 4)}••••${k.slice(-4)}` : '••••••••')
  const copyKey = async (k) => {
    try {
      await navigator.clipboard.writeText(k)
      notify(true, 'Đã sao chép ApiKey.')
    } catch {
      notify(false, 'Không thể sao chép ApiKey.')
    }
  }

  const doSwitch = async (org) => {
    try {
      await api.switchOrg({ orgId: org.id })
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
        claimApprovalLimitL1: editing.claimApprovalLimitL1 === '' ? undefined : Number(editing.claimApprovalLimitL1),
        autoUwMaxSumInsured: editing.autoUwMaxSumInsured === '' ? undefined : Number(editing.autoUwMaxSumInsured),
        renewalLeadDays: editing.renewalLeadDays === '' ? undefined : Number(editing.renewalLeadDays),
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
        <div className="card-header"><h3 className="card-title">Đăng ký Tổ chức / Chi nhánh Đại lý mới</h3></div>
        <div className="form-grid">
          <div><label>Tên chi nhánh / Đại lý *</label><input value={createForm.name} onChange={e => setCreateForm({ ...createForm, name: e.target.value })} placeholder="VD: Chi nhánh Bảo hiểm Miền Nam" /></div>
          <div><label>Mã chi nhánh</label><input value={createForm.code} onChange={e => setCreateForm({ ...createForm, code: e.target.value })} placeholder="HCM-01" /></div>
          <div><label>Mã số thuế</label><input value={createForm.taxCode} onChange={e => setCreateForm({ ...createForm, taxCode: e.target.value })} /></div>
          <div><label>Địa chỉ</label><input value={createForm.address} onChange={e => setCreateForm({ ...createForm, address: e.target.value })} /></div>
          <div><label>Hạn mức duyệt BT L1 (₫)</label><input type="number" value={createForm.claimApprovalLimitL1} onChange={e => setCreateForm({ ...createForm, claimApprovalLimitL1: e.target.value })} placeholder="Để trống = mặc định hệ thống" /></div>
          <div><label>Hạn mức tự động thẩm định (₫)</label><input type="number" value={createForm.autoUwMaxSumInsured} onChange={e => setCreateForm({ ...createForm, autoUwMaxSumInsured: e.target.value })} placeholder="Để trống = mặc định hệ thống" /></div>
          <div><label>Nhắc tái tục trước (ngày)</label><input type="number" value={createForm.renewalLeadDays} onChange={e => setCreateForm({ ...createForm, renewalLeadDays: e.target.value })} placeholder="Để trống = mặc định hệ thống" /></div>
        </div>
        {!consentSaved && (
          <div style={{ marginTop: 12 }}>
            <VinaConsentCheckbox
              consentProfileAndLogin={consentTier1}
              consentPreferencesAndAiHistory={consentTier2}
              onChangeTier1={(v) => { setConsentTier1(v); if (v) setConsentErr(false) }}
              onChangeTier2={setConsentTier2}
              showError={consentErr}
            />
          </div>
        )}
        {consentSaved && <div className="muted" style={{ marginTop: 12 }}>Đã ghi nhận đồng thuận NĐ 13/2023 cho tài khoản {session?.email}.</div>}
        <div style={{ marginTop: 12 }}>
          <button type="button" className="btn sm" disabled={!consentSaved && !consentTier1} onClick={create}>+ Tạo Tổ chức &amp; Chuyển sang làm việc</button>
        </div>
      </div>

      <ExportToolbar
        title="Danh sách Tổ chức &amp; Chuyển tổ chức làm việc"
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
                <th>Khóa truy cập</th>
                <th className="right">Hạn mức duyệt BT L1</th>
                <th>Ngày tạo</th>
                <th>Trạng thái</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(o => (
                <tr key={o.id} onDoubleClick={() => setEditing({ ...o })} title="Nhấp đúp để xem chi tiết">
                  <td className="mono"><b>{o.code || '—'}</b></td>
                  <td>
                    <b>{o.name}</b>
                    {o.isDefault && <span className="badge info" style={{ marginLeft: 6 }}>Mặc định</span>}
                  </td>
                  <td><div>{o.taxCode || '—'}</div><div className="muted">{o.address || '—'}</div></td>
                  <td className="mono">
                    {isAdmin && o.apiKey ? (
                      <>
                        <span>{maskKey(o.apiKey)}</span>{' '}
                        <button type="button" className="btn ghost xs" onClick={() => copyKey(o.apiKey)}>Sao chép</button>
                      </>
                    ) : <span className="muted">••••••••</span>}
                  </td>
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
            <div><label>Hạn mức tự động thẩm định (₫)</label><input type="number" value={editing.autoUwMaxSumInsured ?? ''} onChange={e => setEditing({ ...editing, autoUwMaxSumInsured: e.target.value })} /></div>
            <div><label>Nhắc tái tục trước (ngày)</label><input type="number" value={editing.renewalLeadDays ?? ''} onChange={e => setEditing({ ...editing, renewalLeadDays: e.target.value })} /></div>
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
