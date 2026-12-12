import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ExportToolbar, Modal } from '../components/UiShared'

export function RenewalsPage({ notify }) {
  const nav = useNavigate()
  const [windowFilter, setWindowFilter] = useState('all')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [insurers, setInsurers] = useState([])
  const [renewTarget, setRenewTarget] = useState(null)
  const [contactTarget, setContactTarget] = useState(null)

  const load = (p = page, ps = pageSize) => {
    api.renewals({ window: windowFilter, q, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => {
    api.insurers({ isActive: true }).then(r => setInsurers(Array.isArray(r.data) ? r.data : r.data.items || [])).catch(() => {})
  }, [])

  useEffect(() => { load(page, pageSize) }, [windowFilter, page, pageSize])

  const search = () => {
    setPage(1)
    load(1, pageSize)
  }

  return (
    <>
      <div className="filter-bar">
        <div className="f-item">
          <label>Tìm mã HĐ / Khách hàng / Biển số</label>
          <input placeholder="VD: 51G-678.90, Trần Thị Bình..." value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && search()} />
        </div>
        <div className="f-item" style={{ maxWidth: 220 }}>
          <label>Cửa sổ tái tục</label>
          <select value={windowFilter} onChange={e => { setPage(1); setWindowFilter(e.target.value) }}>
            <option value="all">Tất cả (&lt;= 60 ngày &amp; Hết hạn)</option>
            <option value="30">Sắp hết hạn &lt;= 30 ngày</option>
            <option value="60">Sắp hết hạn &lt;= 60 ngày</option>
            <option value="expired">Đã hết hạn</option>
          </select>
        </div>
        <button type="button" className="btn ghost sm" onClick={search}>Lọc danh sách</button>
        <button type="button" className="btn ghost sm" onClick={() => nav('/endorsements')}>Mở SĐBS Hợp đồng →</button>
      </div>

      <ExportToolbar
        title="Hàng đợi Tái tục Hợp đồng (Renewal Queue 30/60N)"
        subtitle="Tự động tính ưu đãi / tăng phí NCB theo lịch sử bồi thường"
        onNotify={notify}
        onExcel={() => api.exportRenewalsXlsx({ window: windowFilter, q })}
        onPdf={() => api.exportRenewalsPdf({ window: windowFilter, q })}
      />

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead>
              <tr>
                <th>Số HĐ</th>
                <th>Khách hàng / SĐT</th>
                <th>Biển số / Xe</th>
                <th>Hãng BH</th>
                <th>Hết hạn</th>
                <th>Cảnh báo</th>
                <th className="right">Phí cũ</th>
                <th>NCB</th>
                <th className="right">Phí tái tục đề xuất</th>
                <th>Liên hệ</th>
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(r => (
                <tr
                  key={r.policyId}
                  className={`clickable ${r.daysToExpiry <= 7 && !r.alreadyRenewed ? 'alert-row' : ''}`}
                  onClick={() => nav(`/renewals/${r.policyId}`, { state: { renewal: r } })}
                  onDoubleClick={() => { window.getSelection?.()?.removeAllRanges(); nav(`/renewals/${r.policyId}`, { state: { renewal: r } }) }}
                >
                  <td className="mono">
                    <button
                      type="button"
                      className="code-link"
                      onClick={e => { e.stopPropagation(); nav(`/renewals/${r.policyId}`, { state: { renewal: r } }) }}
                    >
                      {r.code}
                    </button>
                  </td>
                  <td>
                    <b>{r.customerName}</b>
                    <div className="muted">{r.customerPhone || '—'}</div>
                  </td>
                  <td>
                    <span className="mono">{r.vehiclePlate}</span>
                    <div className="muted">{r.vehicleModel || '—'} ({r.vehicleYear})</div>
                  </td>
                  <td>{r.insurerName}</td>
                  <td>{fmtDate(r.endDate)}</td>
                  <td>
                    {r.alreadyRenewed
                      ? <Badge text="Đã tái tục" css="success" />
                      : <Badge text={r.daysToExpiry < 0 ? `Quá hạn ${Math.abs(r.daysToExpiry)}N` : `${r.urgencyTier} (${r.daysToExpiry}N)`} css={r.urgencyBadgeCss} />}
                  </td>
                  <td className="right tnum">{fmtMoney(r.premium)}</td>
                  <td>
                    <span className={`badge ${r.ncbDiscountPct < 0 ? 'success' : r.ncbDiscountPct > 0 ? 'danger' : 'secondary'}`}>
                      {r.ncbDiscountPct === 0 ? '0% (Chuẩn)' : `${r.ncbDiscountPct > 0 ? '+' : ''}${r.ncbDiscountPct}%`}
                    </span>
                    <div className="muted">{r.claimCount} vụ BT</div>
                  </td>
                  <td className="right tnum"><b>{fmtMoney(r.suggestedRenewalPremium)}</b></td>
                  <td>
                    <span className="muted">{r.renewalContactCount} lần</span>
                    {r.lastRenewalContactNote && <div className="muted" style={{ maxWidth: 160, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{r.lastRenewalContactNote}</div>}
                  </td>
                  <td onClick={e => e.stopPropagation()}>
                    <div className="row" style={{ gap: 5, flexWrap: 'nowrap' }}>
                      <button type="button" className="btn ghost xs" onClick={() => nav(`/renewals/${r.policyId}`, { state: { renewal: r } })}>Chi tiết</button>
                      <button type="button" className="btn ghost xs" onClick={() => setContactTarget(r)}>Ghi liên hệ</button>
                      {!r.alreadyRenewed && (
                        <button type="button" className="btn xs" onClick={() => setRenewTarget(r)}>Tái tục ngay</button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
              {paged.items.length === 0 && (
                <tr><td colSpan={11} className="muted">Không có hợp đồng nào trong cửa sổ tái tục này.</td></tr>
              )}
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

      {renewTarget && (
        <RenewModal
          item={renewTarget}
          insurers={insurers}
          onClose={() => setRenewTarget(null)}
          onDone={(msg) => { setRenewTarget(null); notify(true, msg); load(page, pageSize) }}
          onErr={(err) => notify(false, err)}
        />
      )}

      {contactTarget && (
        <ContactModal
          item={contactTarget}
          onClose={() => setContactTarget(null)}
          onDone={(msg) => { setContactTarget(null); notify(true, msg); load(page, pageSize) }}
          onErr={(err) => notify(false, err)}
        />
      )}
    </>
  )
}

function RenewModal({ item, insurers, onClose, onDone, onErr }) {
  const defaultStart = new Date(item.endDate) >= new Date(new Date().toDateString())
    ? new Date(new Date(item.endDate).getTime() + 86400000).toISOString().slice(0, 10)
    : new Date().toISOString().slice(0, 10)
  const defaultEnd = new Date(new Date(defaultStart).setFullYear(new Date(defaultStart).getFullYear() + 1)).toISOString().slice(0, 10)

  const [f, setF] = useState({
    insurerId: item.insurerId,
    startDate: defaultStart,
    endDate: defaultEnd,
    sumInsured: item.sumInsured,
    premium: item.suggestedRenewalPremium,
    autoApproveUw: item.type === 0 || item.claimCount === 0,
    note: `Tái tục từ ${item.code} (NCB ${item.ncbDiscountPct}%)`
  })
  const [busy, setBusy] = useState(false)

  const submit = async () => {
    setBusy(true)
    try {
      const r = await api.renewPolicy(item.policyId, {
        insurerId: Number(f.insurerId),
        startDate: f.startDate || null,
        endDate: f.endDate || null,
        sumInsured: Number(f.sumInsured),
        premium: Number(f.premium),
        autoApproveUw: Boolean(f.autoApproveUw),
        note: f.note
      })
      onDone(r.data.msg || 'Đã tạo hợp đồng tái tục thành công.')
    } catch (e) {
      onErr(e.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal title={`Tái tục Hợp đồng ${item.code} — ${item.vehiclePlate}`} onClose={onClose}
      foot={<>
        <button type="button" className="btn gray sm" onClick={onClose}>Hủy</button>
        <button type="button" className="btn sm" disabled={busy} onClick={submit}>{busy ? 'Đang tạo đơn...' : 'Xác nhận Cấp đơn Tái tục'}</button>
      </>}>
      <div className="dl">
        <div className="dl-item"><span className="k">Khách hàng</span><span className="v">{item.customerName}</span></div>
        <div className="dl-item"><span className="k">Loại hình</span><span className="v">{item.typeText}</span></div>
        <div className="dl-item"><span className="k">Lịch sử bồi thường</span><span className="v">{item.claimCount} vụ · NCB {item.ncbDiscountPct > 0 ? `+${item.ncbDiscountPct}%` : `${item.ncbDiscountPct}%`}</span></div>
      </div>
      <div className="form-grid">
        <div>
          <label>Hãng bảo hiểm</label>
          <select value={f.insurerId} onChange={e => setF({ ...f, insurerId: e.target.value })}>
            {insurers.map(i => <option key={i.id} value={i.id}>{i.name}</option>)}
          </select>
        </div>
        <div><label>Số tiền bảo hiểm (₫)</label><input type="number" value={f.sumInsured} onChange={e => setF({ ...f, sumInsured: e.target.value })} /></div>
        <div><label>Ngày hiệu lực mới</label><input type="date" value={f.startDate} onChange={e => setF({ ...f, startDate: e.target.value })} /></div>
        <div><label>Ngày hết hạn mới</label><input type="date" value={f.endDate} onChange={e => setF({ ...f, endDate: e.target.value })} /></div>
        <div><label>Phí tái tục sau NCB (₫)</label><input type="number" value={f.premium} onChange={e => setF({ ...f, premium: e.target.value })} /></div>
        <div><label>Ghi chú tái tục</label><input value={f.note} onChange={e => setF({ ...f, note: e.target.value })} /></div>
      </div>
      <label className="row" style={{ marginTop: 12, cursor: 'pointer' }}>
        <input type="checkbox" checked={f.autoApproveUw} onChange={e => setF({ ...f, autoApproveUw: e.target.checked })} />
        <span>Áp dụng Auto-UW cho đơn tái tục liên tục (khi TNDS bắt buộc hoặc 0 vụ bồi thường)</span>
      </label>
    </Modal>
  )
}

function ContactModal({ item, onClose, onDone, onErr }) {
  const [outcome, setOutcome] = useState('Contacted')
  const [note, setNote] = useState('')
  const submit = async () => {
    try {
      const r = await api.logRenewalContact(item.policyId, { outcome, note })
      onDone(r.data.msg)
    } catch (e) {
      onErr(e.message)
    }
  }
  return (
    <Modal title={`Ghi nhận liên hệ tái tục — ${item.code}`} onClose={onClose}
      foot={<>
        <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
        <button type="button" className="btn sm" onClick={submit}>Lưu lịch sử liên hệ</button>
      </>}>
      <div className="form-grid">
        <div>
          <label>Kết quả liên hệ</label>
          <select value={outcome} onChange={e => setOutcome(e.target.value)}>
            <option value="Contacted">Đã gọi nhắc tái tục</option>
            <option value="Quoted">Đã gửi báo giá NCB</option>
            <option value="FollowUp">Hẹn gọi lại</option>
            <option value="Lost">Khách từ chối / Bán xe</option>
          </select>
        </div>
        <div>
          <label>Nội dung trao đổi</label>
          <input value={note} onChange={e => setNote(e.target.value)} placeholder="VD: Khách đồng ý tái tục trước 5 ngày..." />
        </div>
      </div>
    </Modal>
  )
}
