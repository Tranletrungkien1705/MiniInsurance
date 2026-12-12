import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Icon, WorkflowStepper } from '../components/EnterprisePrimitives'
import { Badge, Flash } from '../components/UiShared'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const ENDORSE_TYPE_LABELS = {
  PlateNumberUpdate: 'Cập nhật Biển số chính thức',
  OwnershipTransfer: 'Sang tên đổi Chủ sở hữu',
  SumInsuredOrRiderChange: 'Điều chỉnh STBH / ĐKBS (+/- pro-rata)',
  LienholderUpdate: 'Bổ sung / Giải chấp Ngân hàng Thụ hưởng'
}

const ENDORSE_STEPS = [
  '1. Lập Phụ lục SĐBS',
  '2. Thẩm định UW',
  '3. Phát hành & Áp dụng HĐ'
]

function endorseStepIdx(status) {
  if (status === 'Issued' || status === 'Approved') return 2
  if (status === 'PendingUW') return 1
  return 0
}

function endorseStatusBadge(status) {
  if (status === 'Issued') return { text: 'Đã phát hành', css: 'success' }
  if (status === 'Approved') return { text: 'Đã duyệt', css: 'success' }
  if (status === 'Rejected') return { text: 'Từ chối', css: 'danger' }
  return { text: 'Chờ duyệt UW', css: 'warning' }
}

export function EndorsementDetailPage({ notify }) {
  const { id } = useParams()
  const nav = useNavigate()
  const loc = useLocation()

  const [item, setItem] = useState(() => loc.state?.endorsement || null)
  const [policy, setPolicy] = useState(null)
  const [siblings, setSiblings] = useState([])
  const [auditLogs, setAuditLogs] = useState([])
  const [showAllAudit, setShowAllAudit] = useState(false)
  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [msg, setMsg] = useState(null)
  const [approver, setApprover] = useState('Thẩm định viên (UW)')
  const [approveNote, setApproveNote] = useState('')
  const [busy, setBusy] = useState(false)

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    notify?.(ok, text)
    setTimeout(() => setMsg(prev => (prev && prev.text === text ? null : prev)), 5000)
  }, [notify])

  const load = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      const res = await api.endorsements({ page: 1, pageSize: 100 })
      const list = res.data?.items || []
      const found = list.find(x => String(x.id) === String(id)) || loc.state?.endorsement || null
      if (!found) {
        setItem(null)
        setLoadErr(`Không tìm thấy phụ lục SĐBS #${id}.`)
        return
      }
      setItem(found)

      const [polR, sibR, audR] = await Promise.allSettled([
        api.policy(found.policyId),
        api.policyEndorsements(found.policyId),
        api.masterList('audit-logs', { page: 1, pageSize: 100 })
      ])
      if (polR.status === 'fulfilled') setPolicy(polR.value.data || null)
      if (sibR.status === 'fulfilled') setSiblings(Array.isArray(sibR.value.data) ? sibR.value.data : [])
      if (audR.status === 'fulfilled') setAuditLogs(audR.value.data?.items || [])
    } catch (e) {
      setLoadErr(e.message || 'Không tải được chi tiết phụ lục SĐBS.')
    } finally {
      setLoading(false)
    }
  }, [id, loc.state])

  useEffect(() => {
    window.scrollTo(0, 0)
    load()
  }, [load])

  const filteredAudits = useMemo(() => {
    if (!item) return []
    if (showAllAudit) return auditLogs.slice(0, 30)
    return auditLogs.filter(a =>
      (a.entityName?.toLowerCase().includes('endorsement') && (String(a.entityId) === String(item.code) || String(a.entityId) === String(item.id)))
      || (a.summary && (a.summary.includes(item.code) || (item.policyCode && a.summary.includes(item.policyCode))))
    )
  }, [auditLogs, item, showAllAudit])

  const exportExcel = useCallback(() => {
    if (!item) return api.exportWorkbook()
    return api.exportCurrentTable(
      'xlsx',
      `Chi tiết Phụ lục SĐBS ${item.code}`,
      ['Trường thông tin', 'Giá trị'],
      [
        ['Mã phụ lục SĐBS', item.code],
        ['Hợp đồng gốc', item.policyCode],
        ['Chủ xe', item.customerName],
        ['Biển số', item.vehiclePlate],
        ['Loại sửa đổi', ENDORSE_TYPE_LABELS[item.endorsementType] || item.endorsementType],
        ['Ngày hiệu lực SĐBS', fmtDate(item.effectiveDate)],
        ['Trước SĐBS', item.beforeSummary || '—'],
        ['Sau SĐBS', item.afterSummary || '—'],
        ['Phí chênh lệch (VNĐ)', Number(item.deltaPremium || 0)],
        ['Trạng thái', item.status],
        ['Người duyệt', item.approvedBy || '—'],
        ['Ghi chú', item.note || '—']
      ],
      `SDBS_${item.code}`
    )
  }, [item])

  useVinaPageExport({
    screenKey: `ins-endorsement-${id}`,
    title: item ? `Phụ lục SĐBS ${item.code} — ${item.policyCode}` : `Chi tiết SĐBS #${id}`,
    onExportExcel: exportExcel,
    onExportPdf: () => item ? api.previewEndorsementPdf(item.id, item.code) : api.exportSummaryPdf()
  }, [id, item, exportExcel])

  const handleDecision = async (approveOk) => {
    if (!item) return
    setBusy(true)
    try {
      const r = await api.approveEndorsement(item.id, {
        approve: approveOk,
        by: approver.trim() || 'Thẩm định viên (UW)',
        note: approveNote.trim() || undefined
      })
      flash(true, r.data?.msg || (approveOk ? 'Đã phê duyệt và phát hành SĐBS.' : 'Đã từ chối phụ lục SĐBS.'))
      await load()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusy(false)
    }
  }

  if (loading && !item) {
    return (
      <div className="ws-page" data-no-row-detail="true">
        <div className="card"><span className="muted">Đang tải không gian Chi tiết Phụ lục SĐBS #{id}...</span></div>
      </div>
    )
  }

  if (loadErr || !item) {
    return (
      <div className="ws-page" data-no-row-detail="true">
        <div className="card">
          <Flash msg={{ ok: false, text: loadErr || 'Không tìm thấy phụ lục SĐBS.' }} />
          <button type="button" className="btn ghost sm" onClick={() => nav('/endorsements')}>← Quay lại danh sách SĐBS</button>
        </div>
      </div>
    )
  }

  const badge = endorseStatusBadge(item.status)
  const deltaVal = Number(item.deltaPremium || 0)
  const basePremium = Number(policy?.premium || 0)

  return (
    <div className="ws-page" data-no-row-detail="true">
      {/* HEADER */}
      <div className="ws-header">
        <div className="ws-breadcrumb-row">
          <div className="ws-breadcrumb">
            <Link to="/">MiniInsurance</Link>
            <span>/</span>
            <Link to="/endorsements">Sửa đổi bổ sung (SĐBS)</Link>
            <span>/</span>
            <strong className="mono">{item.code}</strong>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => nav('/endorsements')}>
              ← Quay lại danh sách SĐBS
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav(`/policies/${item.policyId}`)}>
              Mở Hợp đồng {item.policyCode} →
            </button>
          </div>
        </div>

        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span className="mono">{item.code}</span>
              <span>— {ENDORSE_TYPE_LABELS[item.endorsementType] || item.endorsementType}</span>
              <Badge text={badge.text} css={badge.css} />
            </h1>
            <div className="ws-subtitle">
              <span>HĐ gốc: <button type="button" className="code-link" onClick={() => nav(`/policies/${item.policyId}`)}>{item.policyCode}</button></span>
              <span>· Chủ xe: <b>{item.customerName}</b></span>
              <span>· Biển số: <b className="mono">{item.vehiclePlate}</b></span>
              <span>· Hiệu lực SĐBS: <b>{fmtDate(item.effectiveDate)}</b></span>
            </div>
          </div>

          <div className="ws-actions">
            <button type="button" className="btn ghost sm" onClick={() => api.previewEndorsementPdf(item.id, item.code).catch(e => flash(false, e.message))}>
              <Icon name="printer" size={14} /><span>Xem Phụ lục PDF</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => api.exportEndorsementPdf(item.id, item.code).catch(e => flash(false, e.message))}>
              <Icon name="fileCheck" size={14} /><span>Tải Phụ lục (.pdf)</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => exportExcel().catch(e => flash(false, e.message))}>
              <span>Xuất Excel</span>
            </button>
          </div>
        </div>

        {item.status !== 'Rejected' ? (
          <WorkflowStepper steps={ENDORSE_STEPS} currentIdx={endorseStepIdx(item.status)} />
        ) : (
          <div className="ws-inline-panel danger" style={{ padding: '10px 14px' }}>
            <strong>Phụ lục SĐBS đã bị Từ chối</strong> — Người xử lý: <b>{item.approvedBy || '—'}</b> ({fmtDate(item.approvedAt)}) {item.note ? `· Ghi chú: ${item.note}` : ''}
          </div>
        )}
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* 4 KPI CARDS */}
      <div className="ws-kpi-4">
        <div className="ws-kpi-card">
          <span className="k-label">Loại Sửa đổi Bổ sung</span>
          <span className="k-val" style={{ fontSize: 15.5 }}>{ENDORSE_TYPE_LABELS[item.endorsementType] || item.endorsementType}</span>
          <span className="k-sub">Mã loại: <span className="mono">{item.endorsementType}</span></span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Phí chênh lệch (Delta Pro-Rata)</span>
          <span className="k-val" style={{ color: deltaVal > 0 ? 'var(--brand)' : deltaVal < 0 ? 'var(--warn)' : 'var(--text)' }}>
            {deltaVal > 0 ? `+${fmtMoney(deltaVal)}` : fmtMoney(deltaVal)}
          </span>
          <span className="k-sub">{deltaVal === 0 ? 'SĐBS phi tài chính (0 ₫)' : deltaVal > 0 ? 'Thu bổ sung phí bảo hiểm' : 'Hoàn giảm phí pro-rata'}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Ngày hiệu lực &amp; Ngày lập</span>
          <span className="k-val" style={{ fontSize: 16.5 }}>{fmtDate(item.effectiveDate)}</span>
          <span className="k-sub">Ngày tạo: {fmtDate(item.createdAt)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Thẩm định &amp; Phát hành</span>
          <span className="k-val" style={{ fontSize: 16.5, color: badge.css === 'success' ? 'var(--ok)' : badge.css === 'danger' ? 'var(--err)' : 'var(--warn)' }}>
            {badge.text}
          </span>
          <span className="k-sub">{item.approvedBy ? `${item.approvedBy} · ${fmtDate(item.approvedAt)}` : 'Đang chờ thẩm định viên UW'}</span>
        </div>
      </div>

      {/* MAIN + SIDE */}
      <div className="ws-grid-main-side">
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
          {/* 1. BEFORE / AFTER DIFF */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">1. So sánh Nội dung Trước &amp; Sau SĐBS (Before / After)</h3>
              <Badge text={item.code} css="primary" />
            </div>
            <div className="ws-grid-2" style={{ gap: 12, marginBottom: 14 }}>
              <div className="ws-inline-panel" style={{ background: '#f8fafc' }}>
                <div className="muted" style={{ fontWeight: 700, textTransform: 'uppercase', fontSize: 11 }}>Trước khi Sửa đổi (Before)</div>
                <div style={{ fontSize: 14.5, fontWeight: 700, marginTop: 6, color: 'var(--text-secondary)' }}>
                  {item.beforeSummary || '—'}
                </div>
              </div>
              <div className="ws-inline-panel ok">
                <div className="muted" style={{ fontWeight: 700, textTransform: 'uppercase', fontSize: 11, color: 'var(--brand)' }}>Sau khi Sửa đổi (After)</div>
                <div style={{ fontSize: 14.5, fontWeight: 800, marginTop: 6, color: 'var(--brand)' }}>
                  {item.afterSummary || '—'}
                </div>
              </div>
            </div>

            <div className="dl" style={{ marginBottom: 0 }}>
              <div className="dl-item"><span className="k">Biển số mới</span><span className="v mono">{item.newPlate || 'Không đổi'}</span></div>
              <div className="dl-item"><span className="k">Chủ xe mới</span><span className="v">{item.newCustomerName || 'Không đổi'}</span></div>
              <div className="dl-item"><span className="k">STBH mới</span><span className="v tnum">{item.newSumInsured != null ? fmtMoney(item.newSumInsured) : 'Không đổi'}</span></div>
              <div className="dl-item"><span className="k">Ngân hàng thụ hưởng mới</span><span className="v">{item.newLienholderBank || (item.endorsementType === 'LienholderUpdate' ? 'Giải chấp / Không' : 'Không đổi')}</span></div>
            </div>

            {item.note && (
              <div className="ws-inline-panel" style={{ marginTop: 12, padding: '10px 12px', background: '#f8fafc' }}>
                <div className="muted" style={{ fontWeight: 700, fontSize: 11, textTransform: 'uppercase' }}>Lý do / Ghi chú SĐBS</div>
                <div style={{ marginTop: 4 }}>{item.note}</div>
              </div>
            )}
          </div>

          {/* 2. LINKED POLICY DOSSIER */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">2. Thông tin Hợp đồng Bảo hiểm Liên kết</h3>
              <button type="button" className="btn ghost sm" onClick={() => nav(`/policies/${item.policyId}`)}>
                Mở hồ sơ HĐ {item.policyCode} →
              </button>
            </div>
            {policy ? (
              <div className="dl" style={{ marginBottom: 0 }}>
                <div className="dl-item">
                  <span className="k">Số Hợp đồng</span>
                  <span className="v">
                    <button type="button" className="code-link" onClick={() => nav(`/policies/${policy.id}`)}>{policy.code}</button>
                  </span>
                </div>
                <div className="dl-item"><span className="k">Trạng thái HĐ</span><span className="v"><Badge text={policy.statusText} css={policy.statusCss} /></span></div>
                <div className="dl-item"><span className="k">Chủ xe / SĐT</span><span className="v">{policy.customerName} · {policy.customerPhone || '—'}</span></div>
                <div className="dl-item"><span className="k">Phương tiện</span><span className="v"><span className="mono">{policy.vehiclePlate}</span> · {policy.vehicleModel || '—'} ({policy.vehicleYear})</span></div>
                <div className="dl-item"><span className="k">Hãng Bảo hiểm</span><span className="v">{policy.insurer || '—'}</span></div>
                <div className="dl-item"><span className="k">Loại hình BH</span><span className="v">{policy.typeText || '—'}</span></div>
                <div className="dl-item"><span className="k">STBH hiện hành</span><span className="v tnum">{fmtMoney(policy.sumInsured)}</span></div>
                <div className="dl-item"><span className="k">Phí BH / Đã thu</span><span className="v tnum">{fmtMoney(policy.premium)} / {fmtMoney(policy.paid)}</span></div>
                <div className="dl-item"><span className="k">Thời hạn HĐ</span><span className="v">{fmtDate(policy.startDate)} → {fmtDate(policy.endDate)}</span></div>
                <div className="dl-item"><span className="k">Ngân hàng thụ hưởng</span><span className="v">{policy.lienholderBank || 'Không có'}</span></div>
              </div>
            ) : (
              <div className="muted">Không tải được chi tiết hợp đồng gốc #{item.policyId}.</div>
            )}
          </div>

          {/* 3. SIBLING ENDORSEMENTS ON SAME POLICY */}
          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">3. Lịch sử Các Phụ lục SĐBS của Hợp đồng {item.policyCode} ({siblings.length})</h3>
              <span className="muted">Bấm dòng để chuyển nhanh phụ lục</span>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Mã SĐBS</th>
                    <th>Loại sửa đổi</th>
                    <th>Nội dung sau SĐBS</th>
                    <th className="right">Chênh lệch phí</th>
                    <th>Hiệu lực</th>
                    <th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {siblings.map(s => {
                    const sb = endorseStatusBadge(s.status)
                    const isCur = String(s.id) === String(item.id)
                    return (
                      <tr
                        key={s.id}
                        className="clickable"
                        style={isCur ? { background: 'var(--brand-soft)' } : undefined}
                        onClick={() => nav(`/endorsements/${s.id}`)}
                      >
                        <td className="mono">
                          <button type="button" className="code-link" onClick={ev => { ev.stopPropagation(); nav(`/endorsements/${s.id}`) }}>{s.code}</button>
                          {isCur && <span style={{ marginLeft: 6 }}><Badge text="Hiện tại" css="primary" /></span>}
                        </td>
                        <td>{ENDORSE_TYPE_LABELS[s.endorsementType] || s.endorsementType}</td>
                        <td>{s.afterSummary}</td>
                        <td className="right tnum">{fmtMoney(s.deltaPremium)}</td>
                        <td>{fmtDate(s.effectiveDate)}</td>
                        <td><Badge text={sb.text} css={sb.css} /></td>
                      </tr>
                    )
                  })}
                  {siblings.length === 0 && (
                    <tr><td colSpan={6} className="muted">Chưa có phụ lục nào khác trên hợp đồng này.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {/* 4. AUDIT LOG */}
          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">4. Nhật ký Audit SĐBS ({filteredAudits.length})</h3>
              <label className="row" style={{ margin: 0, cursor: 'pointer', fontSize: 12 }}>
                <input type="checkbox" checked={showAllAudit} onChange={e => setShowAllAudit(e.target.checked)} />
                <span>Hiện toàn bộ Audit của tổ chức</span>
              </label>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Thời gian</th>
                    <th>Đối tượng</th>
                    <th>Hành động</th>
                    <th>Người thực hiện</th>
                    <th>Diễn giải chi tiết</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredAudits.map(a => (
                    <tr key={a.id}>
                      <td className="mono">{fmtDate(a.createdAt)}</td>
                      <td className="mono">{a.entityName} · {a.entityId}</td>
                      <td><Badge text={a.action} css="info" /></td>
                      <td>{a.actorName} <span className="muted">({a.actorRole})</span></td>
                      <td>{a.summary}</td>
                    </tr>
                  ))}
                  {filteredAudits.length === 0 && (
                    <tr><td colSpan={5} className="muted">Chưa có bản ghi nhật ký khớp trực tiếp mã {item.code}. Bật "Hiện toàn bộ Audit của tổ chức" để xem thêm.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>

        {/* RIGHT STICKY PANEL: PREMIUM ADJUSTMENT + APPROVAL / ISSUE ACTIONS */}
        <aside style={{ display: 'flex', flexDirection: 'column', gap: 14, position: 'sticky', top: 72 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Điều chỉnh Phí &amp; Phê duyệt SĐBS</h3>
              <Badge text={badge.text} css={badge.css} />
            </div>

            <div className="ws-breakdown">
              <div className="ws-breakdown-row">
                <span className="muted">Phí năm hiện hành trên HĐ</span>
                <strong className="tnum">{fmtMoney(basePremium)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Chênh lệch phí SĐBS (Delta)</span>
                <strong className="tnum" style={{ color: deltaVal > 0 ? 'var(--brand)' : deltaVal < 0 ? 'var(--warn)' : 'var(--text)' }}>
                  {deltaVal > 0 ? `+${fmtMoney(deltaVal)}` : fmtMoney(deltaVal)}
                </strong>
              </div>
              <div className="ws-breakdown-row total">
                <span>Phí dự kiến sau áp dụng</span>
                <span className="tnum">{fmtMoney(item.status === 'Issued' || item.status === 'Approved' ? basePremium : basePremium + deltaVal)}</span>
              </div>
            </div>

            {item.status === 'PendingUW' ? (
              <div style={{ marginTop: 14, display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div>
                  <label>Người phê duyệt (UW)</label>
                  <input value={approver} onChange={e => setApprover(e.target.value)} />
                </div>
                <div>
                  <label>Ghi chú phê duyệt / Lý do từ chối</label>
                  <textarea rows={2} value={approveNote} onChange={e => setApproveNote(e.target.value)} placeholder="VD: Đã đối chiếu đăng ký xe mới / công văn giải chấp..." />
                </div>
                <button type="button" className="btn success" disabled={busy} onClick={() => handleDecision(true)} style={{ width: '100%' }}>
                  {busy ? 'Đang xử lý...' : '✓ Phê duyệt & Phát hành Phụ lục SĐBS'}
                </button>
                <button type="button" className="btn danger" disabled={busy} onClick={() => handleDecision(false)} style={{ width: '100%' }}>
                  ✕ Từ chối Phụ lục SĐBS
                </button>
              </div>
            ) : (
              <div className={`ws-inline-panel ${item.status === 'Rejected' ? 'danger' : 'ok'}`} style={{ marginTop: 14, padding: '10px 12px' }}>
                <div style={{ fontWeight: 700 }}>{item.status === 'Rejected' ? 'Đã từ chối SĐBS' : 'Đã phát hành & cập nhật vào Hợp đồng'}</div>
                <div className="muted" style={{ marginTop: 4 }}>
                  Người duyệt: <b>{item.approvedBy || '—'}</b> · Thời điểm: <b>{fmtDate(item.approvedAt)}</b>
                </div>
              </div>
            )}

            <div style={{ display: 'flex', flexDirection: 'column', gap: 8, marginTop: 12 }}>
              <button type="button" className="btn ghost" onClick={() => api.previewEndorsementPdf(item.id, item.code).catch(e => flash(false, e.message))} style={{ width: '100%' }}>
                Xem trước Phụ lục SĐBS (.pdf)
              </button>
              <button type="button" className="btn ghost" onClick={() => nav(`/policies/${item.policyId}`)} style={{ width: '100%' }}>
                Mở Hợp đồng {item.policyCode} →
              </button>
            </div>
          </div>
        </aside>
      </div>
    </div>
  )
}
