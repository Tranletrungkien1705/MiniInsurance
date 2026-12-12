import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Icon } from '../components/EnterprisePrimitives'
import { Badge, Flash } from '../components/UiShared'
import { useVinaPageExport } from '../vinacore-ui/index.js'

const OUTCOME_LABELS = {
  Contacted: 'Đã gọi nhắc tái tục',
  Quoted: 'Đã gửi báo giá NCB',
  FollowUp: 'Hẹn gọi lại',
  Lost: 'Khách từ chối / Bán xe'
}

function calcDefaultRenewalDates(endDate) {
  const endObj = endDate ? new Date(endDate) : new Date()
  const todayStart = new Date(new Date().toDateString())
  const start = endObj >= todayStart
    ? new Date(endObj.getTime() + 86400000)
    : new Date()
  const startStr = start.toISOString().slice(0, 10)
  const endNext = new Date(start)
  endNext.setFullYear(endNext.getFullYear() + 1)
  const endStr = endNext.toISOString().slice(0, 10)
  return { startStr, endStr }
}

export function RenewalDetailPage({ notify }) {
  const { id } = useParams()
  const policyId = Number(id)
  const nav = useNavigate()
  const loc = useLocation()

  const [renewal, setRenewal] = useState(() => loc.state?.renewal || null)
  const [policy, setPolicy] = useState(null)
  const [vehicleDetail, setVehicleDetail] = useState(null)
  const [insurers, setInsurers] = useState([])
  const [auditLogs, setAuditLogs] = useState([])
  const [loading, setLoading] = useState(true)
  const [loadErr, setLoadErr] = useState('')
  const [msg, setMsg] = useState(null)

  const [renewForm, setRenewForm] = useState({
    insurerId: '',
    startDate: '',
    endDate: '',
    sumInsured: 0,
    premium: 0,
    autoApproveUw: false,
    note: ''
  })
  const [renewBusy, setRenewBusy] = useState(false)
  const [newPolicyId, setNewPolicyId] = useState(null)

  const [contactOutcome, setContactOutcome] = useState('Contacted')
  const [contactNote, setContactNote] = useState('')
  const [contactBusy, setContactBusy] = useState(false)

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    notify?.(ok, text)
    setTimeout(() => setMsg(prev => (prev && prev.text === text ? null : prev)), 5000)
  }, [notify])

  const load = useCallback(async () => {
    setLoading(true)
    setLoadErr('')
    try {
      const [renR, polR, insR, audR] = await Promise.allSettled([
        api.renewals({ window: 'all', page: 1, pageSize: 100 }),
        api.policy(policyId),
        api.insurers({ isActive: true }),
        api.masterList('audit-logs', { page: 1, pageSize: 100 })
      ])

      const renList = renR.status === 'fulfilled'
        ? (Array.isArray(renR.value.data) ? renR.value.data : renR.value.data?.items || [])
        : []
      const foundRen = renList.find(x => Number(x.policyId) === policyId) || loc.state?.renewal || null
      const polData = polR.status === 'fulfilled' ? polR.value.data : null

      if (!foundRen && !polData) {
        setLoadErr(`Không tìm thấy hồ sơ tái tục cho hợp đồng #${id}.`)
        return
      }

      setRenewal(foundRen)
      setPolicy(polData)

      if (insR.status === 'fulfilled') {
        const iList = Array.isArray(insR.value.data) ? insR.value.data : insR.value.data?.items || []
        setInsurers(iList)
      }
      if (audR.status === 'fulfilled') {
        setAuditLogs(audR.value.data?.items || [])
      }

      const endDate = foundRen?.endDate || polData?.endDate
      const { startStr, endStr } = calcDefaultRenewalDates(endDate)
      const ncbPct = foundRen?.ncbDiscountPct ?? polData?.ncbDiscountPct ?? 0
      const oldPremium = Number(foundRen?.premium ?? polData?.premium ?? 0)
      const suggested = foundRen?.suggestedRenewalPremium ?? Math.round(oldPremium * (1 + Number(ncbPct) / 100))
      const claimCount = foundRen?.claimCount ?? (polData?.claims?.length || 0)
      const typeNum = foundRen?.type ?? polData?.type ?? 1

      setRenewForm({
        insurerId: foundRen?.insurerId ?? polData?.insurerId ?? '',
        startDate: startStr,
        endDate: endStr,
        sumInsured: Number(foundRen?.sumInsured ?? polData?.sumInsured ?? 0),
        premium: Number(suggested),
        autoApproveUw: typeNum === 0 || claimCount === 0,
        note: `Tái tục từ ${foundRen?.code || polData?.code || `#${policyId}`} (NCB ${ncbPct > 0 ? `+${ncbPct}` : ncbPct}%)`
      })

      if (foundRen?.renewedPolicyId) {
        setNewPolicyId(foundRen.renewedPolicyId)
      }

      const plate = polData?.vehiclePlate || foundRen?.vehiclePlate
      if (plate) {
        api.masterList('vehicles', { q: plate, page: 1, pageSize: 10 })
          .then(vr => {
            const vList = vr.data?.items || []
            setVehicleDetail(vList.find(v => v.id === polData?.vehicleId) || vList[0] || null)
          })
          .catch(() => {})
      }
    } catch (e) {
      setLoadErr(e.message || 'Không tải được hồ sơ tái tục.')
    } finally {
      setLoading(false)
    }
  }, [policyId, id, loc.state])

  useEffect(() => {
    window.scrollTo(0, 0)
    load()
  }, [load])

  const claims = useMemo(() => policy?.claims || [], [policy])

  const lossMetrics = useMemo(() => {
    const premium = Number(renewal?.premium ?? policy?.premium ?? 0)
    const incurred = claims.reduce((sum, c) => sum + Number(c.netApprovedAmount ?? c.assessedAmount ?? c.claimAmount ?? 0), 0)
    const paid = claims.filter(c => c.status === 3).reduce((sum, c) => sum + Number(c.netApprovedAmount ?? c.assessedAmount ?? c.claimAmount ?? 0), 0)
    const ratio = premium > 0 ? Math.round((incurred / premium) * 1000) / 10 : 0
    return { incurred, paid, ratio, count: renewal?.claimCount ?? claims.length }
  }, [claims, renewal, policy])

  const relatedAudits = useMemo(() => {
    const code = renewal?.code || policy?.code || ''
    return auditLogs.filter(a =>
      (code && a.summary && a.summary.includes(code))
      || (String(a.entityId) === String(policyId) && a.entityName?.toLowerCase().includes('policy'))
      || (a.action && a.action.toLowerCase().includes('renew') && code && a.summary?.includes(code))
    )
  }, [auditLogs, renewal, policy, policyId])

  const exportExcel = useCallback(() => {
    const code = renewal?.code || policy?.code || `#${policyId}`
    return api.exportCurrentTable(
      'xlsx',
      `Hồ sơ Tái tục ${code}`,
      ['Chỉ tiêu', 'Giá trị'],
      [
        ['Số HĐ sắp hết hạn', code],
        ['Chủ xe', renewal?.customerName || policy?.customerName || '—'],
        ['SĐT', renewal?.customerPhone || policy?.customerPhone || '—'],
        ['Biển số', renewal?.vehiclePlate || policy?.vehiclePlate || '—'],
        ['Hãng BH', renewal?.insurerName || policy?.insurer || '—'],
        ['Ngày hết hạn', fmtDate(renewal?.endDate || policy?.endDate)],
        ['Phí năm cũ (VNĐ)', Number(renewal?.premium ?? policy?.premium ?? 0)],
        ['Số vụ bồi thường', lossMetrics.count],
        ['Tỷ lệ tổn thất (Loss Ratio %)', lossMetrics.ratio],
        ['NCB áp dụng (%)', Number(renewal?.ncbDiscountPct ?? policy?.ncbDiscountPct ?? 0)],
        ['Phí tái tục đề xuất (VNĐ)', Number(renewForm.premium || renewal?.suggestedRenewalPremium || 0)],
        ['Số lần liên hệ', Number(renewal?.renewalContactCount ?? policy?.renewalContactCount ?? 0)]
      ],
      `TaiTuc_${code}`
    )
  }, [renewal, policy, policyId, lossMetrics, renewForm.premium])

  const exportPdf = useCallback(() => {
    const code = renewal?.code || policy?.code || `#${policyId}`
    return api.exportCurrentTable(
      'pdf',
      `HỒ SƠ ĐỀ XUẤT TÁI TỤC HỢP ĐỒNG — ${code}`,
      ['Hạng mục', 'Chi tiết'],
      [
        ['Hợp đồng / Chủ xe', `${code} — ${renewal?.customerName || policy?.customerName || '—'}`],
        ['Biển số / Dòng xe', `${renewal?.vehiclePlate || policy?.vehiclePlate || '—'} · ${renewal?.vehicleModel || policy?.vehicleModel || '—'}`],
        ['Hãng BH / Ngày hết hạn', `${renewal?.insurerName || policy?.insurer || '—'} · ${fmtDate(renewal?.endDate || policy?.endDate)}`],
        ['Phí cũ / Phí tái tục đề xuất', `${fmtMoney(renewal?.premium ?? policy?.premium)} → ${fmtMoney(renewForm.premium || renewal?.suggestedRenewalPremium)}`],
        ['Bồi thường / Loss Ratio / NCB', `${lossMetrics.count} vụ · LR ${lossMetrics.ratio}% · NCB ${renewal?.ncbDiscountPct ?? 0}%`],
        ['Liên hệ gần nhất', `${renewal?.renewalContactCount ?? policy?.renewalContactCount ?? 0} lần · ${renewal?.lastRenewalContactNote || policy?.lastRenewalContactNote || 'Chưa ghi nhận'}`]
      ]
    )
  }, [renewal, policy, policyId, lossMetrics, renewForm.premium])

  useVinaPageExport({
    screenKey: `ins-renewal-${policyId}`,
    title: `Chi tiết Tái tục ${renewal?.code || policy?.code || `#${policyId}`}`,
    onExportExcel: exportExcel,
    onExportPdf: exportPdf
  }, [policyId, renewal, policy, exportExcel, exportPdf])

  const handleLogContact = async (e) => {
    e?.preventDefault()
    setContactBusy(true)
    try {
      const r = await api.logRenewalContact(policyId, {
        outcome: contactOutcome,
        note: contactNote.trim() || OUTCOME_LABELS[contactOutcome] || 'Đã liên hệ khách hàng tái tục'
      })
      setContactNote('')
      flash(true, r.data?.msg || 'Đã ghi nhận lịch sử liên hệ nhắc tái tục.')
      await load()
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setContactBusy(false)
    }
  }

  const handleRenew = async (e) => {
    e?.preventDefault()
    setRenewBusy(true)
    try {
      const r = await api.renewPolicy(policyId, {
        insurerId: Number(renewForm.insurerId),
        startDate: renewForm.startDate || null,
        endDate: renewForm.endDate || null,
        sumInsured: Number(renewForm.sumInsured),
        premium: Number(renewForm.premium),
        autoApproveUw: Boolean(renewForm.autoApproveUw),
        note: renewForm.note?.trim() || null
      })
      if (r.data?.newPolicyId) setNewPolicyId(r.data.newPolicyId)
      flash(true, r.data?.msg || 'Đã cấp hợp đồng tái tục thành công!')
      await load()
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setRenewBusy(false)
    }
  }

  if (loading && !renewal && !policy) {
    return (
      <div className="ws-page" data-no-row-detail="true">
        <div className="card"><span className="muted">Đang tải không gian Chi tiết Tái tục #{id}...</span></div>
      </div>
    )
  }

  if (loadErr && !renewal && !policy) {
    return (
      <div className="ws-page" data-no-row-detail="true">
        <div className="card">
          <Flash msg={{ ok: false, text: loadErr }} />
          <button type="button" className="btn ghost sm" onClick={() => nav('/renewals')}>← Quay lại Hàng đợi Tái tục</button>
        </div>
      </div>
    )
  }

  const code = renewal?.code || policy?.code || `#${policyId}`
  const customerName = renewal?.customerName || policy?.customerName || '—'
  const customerPhone = renewal?.customerPhone || policy?.customerPhone || '—'
  const vehiclePlate = renewal?.vehiclePlate || policy?.vehiclePlate || '—'
  const vehicleModel = renewal?.vehicleModel || policy?.vehicleModel || '—'
  const vehicleYear = renewal?.vehicleYear || policy?.vehicleYear || '—'
  const insurerName = renewal?.insurerName || policy?.insurer || '—'
  const typeText = renewal?.typeText || policy?.typeText || '—'
  const endDate = renewal?.endDate || policy?.endDate
  const daysToExpiry = renewal?.daysToExpiry ?? policy?.daysToExpiry ?? 0
  const alreadyRenewed = Boolean(renewal?.alreadyRenewed || newPolicyId)
  const targetNewPolicyId = newPolicyId || renewal?.renewedPolicyId
  const ncbPct = Number(renewal?.ncbDiscountPct ?? policy?.ncbDiscountPct ?? 0)
  const oldPremium = Number(renewal?.premium ?? policy?.premium ?? 0)
  const suggestedPremium = Number(renewal?.suggestedRenewalPremium ?? renewForm.premium ?? oldPremium)
  const contactCount = Number(renewal?.renewalContactCount ?? policy?.renewalContactCount ?? 0)
  const lastContactAt = renewal?.lastRenewalContactAt || policy?.lastRenewalContactAt
  const lastContactNote = renewal?.lastRenewalContactNote || policy?.lastRenewalContactNote
  const lastOutcome = renewal?.renewalOutcome || policy?.renewalOutcome

  return (
    <div className="ws-page" data-no-row-detail="true">
      {/* HEADER */}
      <div className="ws-header">
        <div className="ws-breadcrumb-row">
          <div className="ws-breadcrumb">
            <Link to="/">MiniInsurance</Link>
            <span>/</span>
            <Link to="/renewals">Hàng đợi Tái tục (30/60N)</Link>
            <span>/</span>
            <strong className="mono">{code}</strong>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => nav('/renewals')}>
              ← Quay lại Hàng đợi Tái tục
            </button>
            <button type="button" className="btn ghost sm" onClick={() => nav(`/policies/${policyId}`)}>
              Xem HĐ gốc {code} →
            </button>
          </div>
        </div>

        <div className="ws-title-bar">
          <div className="ws-title-meta">
            <h1 className="ws-title">
              <span className="mono">{code}</span>
              <span>— {customerName}</span>
              {alreadyRenewed ? (
                <Badge text="Đã tái tục" css="success" />
              ) : (
                <Badge
                  text={daysToExpiry < 0 ? `Quá hạn ${Math.abs(daysToExpiry)} ngày` : `${renewal?.urgencyTier || 'Sắp hết hạn'} (${daysToExpiry}N)`}
                  css={renewal?.urgencyBadgeCss || (daysToExpiry <= 7 ? 'danger' : 'warning')}
                />
              )}
              <Badge text={`NCB ${ncbPct > 0 ? `+${ncbPct}%` : `${ncbPct}%`}`} css={ncbPct < 0 ? 'success' : ncbPct > 0 ? 'danger' : 'secondary'} />
            </h1>
            <div className="ws-subtitle">
              <span>Biển số: <b className="mono">{vehiclePlate}</b> ({vehicleModel} · {vehicleYear})</span>
              <span>· Hãng BH: <b>{insurerName}</b></span>
              <span>· Loại hình: <b>{typeText}</b></span>
              <span>· Hết hạn: <b>{fmtDate(endDate)}</b></span>
            </div>
          </div>

          <div className="ws-actions">
            <button type="button" className="btn ghost sm" onClick={() => exportExcel().catch(e => flash(false, e.message))}>
              <Icon name="fileCheck" size={14} /><span>Xuất Excel</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => exportPdf().catch(e => flash(false, e.message))}>
              <Icon name="printer" size={14} /><span>Xuất PDF</span>
            </button>
            {targetNewPolicyId && (
              <button type="button" className="btn success sm" onClick={() => nav(`/policies/${targetNewPolicyId}`)}>
                Mở HĐ Tái tục mới →
              </button>
            )}
          </div>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {alreadyRenewed && targetNewPolicyId && (
        <div className="ws-inline-panel ok">
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <div>
              <strong>✓ Hợp đồng {code} đã được cấp đơn tái tục nối tiếp!</strong>
              <div className="muted">Bạn có thể chuyển thẳng sang hợp đồng tái tục mới để duyệt UW hoặc ghi nhận thu phí.</div>
            </div>
            <button type="button" className="btn sm" onClick={() => nav(`/policies/${targetNewPolicyId}`)}>
              Mở Hợp đồng Tái tục #{targetNewPolicyId} →
            </button>
          </div>
        </div>
      )}

      {/* 4 KPI CARDS */}
      <div className="ws-kpi-4">
        <div className="ws-kpi-card">
          <span className="k-label">Hạn hiệu lực HĐ gốc</span>
          <span className="k-val" style={{ color: daysToExpiry <= 7 && !alreadyRenewed ? 'var(--err)' : 'var(--text)' }}>
            {fmtDate(endDate)}
          </span>
          <span className="k-sub">{daysToExpiry < 0 ? `Quá hạn ${Math.abs(daysToExpiry)} ngày` : `Còn ${daysToExpiry} ngày đến hạn tái tục`}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Phí tái tục đề xuất (sau NCB)</span>
          <span className="k-val" style={{ color: 'var(--brand)' }}>{fmtMoney(suggestedPremium)}</span>
          <span className="k-sub">Phí năm cũ: {fmtMoney(oldPremium)} · NCB: {ncbPct > 0 ? `+${ncbPct}%` : `${ncbPct}%`}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Tỷ lệ Tổn thất (Loss Ratio)</span>
          <span className="k-val" style={{ color: lossMetrics.ratio >= 65 ? 'var(--err)' : lossMetrics.ratio > 0 ? 'var(--warn)' : 'var(--ok)' }}>
            {lossMetrics.ratio}%
          </span>
          <span className="k-sub">{lossMetrics.count} vụ BT · Phát sinh: {fmtMoney(lossMetrics.incurred)}</span>
        </div>
        <div className="ws-kpi-card">
          <span className="k-label">Lịch sử Liên hệ CSKH</span>
          <span className="k-val">{contactCount} lần</span>
          <span className="k-sub">{lastOutcome ? `${OUTCOME_LABELS[lastOutcome] || lastOutcome} · ${fmtDate(lastContactAt)}` : 'Chưa ghi nhận liên hệ'}</span>
        </div>
      </div>

      {/* MAIN + SIDE */}
      <div className="ws-grid-main-side">
        {/* LEFT COLUMN */}
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
          {/* 1. EXPIRING POLICY DOSSIER */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">1. Hồ sơ Hợp đồng Sắp hết hạn (Expiring Policy Dossier)</h3>
              <button type="button" className="btn ghost sm" onClick={() => nav(`/policies/${policyId}`)}>
                Xem chi tiết HĐ {code} →
              </button>
            </div>
            <div className="dl" style={{ marginBottom: 0 }}>
              <div className="dl-item">
                <span className="k">Số Hợp đồng gốc</span>
                <span className="v"><button type="button" className="code-link" onClick={() => nav(`/policies/${policyId}`)}>{code}</button></span>
              </div>
              <div className="dl-item"><span className="k">Chủ xe / SĐT</span><span className="v">{customerName} · {customerPhone}</span></div>
              <div className="dl-item"><span className="k">Biển số / Dòng xe</span><span className="v"><span className="mono">{vehiclePlate}</span> · {vehicleModel} ({vehicleYear})</span></div>
              <div className="dl-item"><span className="k">Số khung VIN</span><span className="v mono">{vehicleDetail?.vinNumber || '—'}</span></div>
              <div className="dl-item"><span className="k">Hãng Bảo hiểm</span><span className="v">{insurerName}</span></div>
              <div className="dl-item"><span className="k">Loại hình / Khấu trừ</span><span className="v">{typeText} · KT {fmtMoney(policy?.deductibleAmount ?? 500000)}</span></div>
              <div className="dl-item"><span className="k">Số tiền BH (STBH)</span><span className="v tnum">{fmtMoney(renewal?.sumInsured ?? policy?.sumInsured)}</span></div>
              <div className="dl-item"><span className="k">Hiệu lực năm cũ</span><span className="v">{fmtDate(policy?.startDate)} → {fmtDate(endDate)}</span></div>
              <div className="dl-item"><span className="k">Ngân hàng thụ hưởng</span><span className="v">{policy?.lienholderBank || 'Không có'}</span></div>
              <div className="dl-item">
                <span className="k">ĐKBS năm cũ</span>
                <span className="v">
                  {[
                    policy?.includesFloodClause && 'Thủy kích',
                    policy?.includesTheftClause && 'Mất cắp BP',
                    policy?.includesGenuineGarage && 'Chính hãng'
                  ].filter(Boolean).join(', ') || 'Tiêu chuẩn'}
                </span>
              </div>
            </div>
          </div>

          {/* 2. CLAIM HISTORY & LOSS RATIO */}
          <div className="card" style={{ padding: 0, marginBottom: 0 }}>
            <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
              <h3 className="card-title">2. Lịch sử Bồi thường &amp; Đánh giá Tỷ lệ Tổn thất ({claims.length} vụ)</h3>
              <Badge text={`Loss Ratio ${lossMetrics.ratio}%`} css={lossMetrics.ratio >= 65 ? 'danger' : lossMetrics.ratio > 0 ? 'warning' : 'success'} />
            </div>
            <div style={{ padding: '12px 18px 0' }}>
              <div className={`ws-inline-panel ${lossMetrics.count === 0 ? 'ok' : lossMetrics.ratio >= 65 ? 'danger' : 'warn'}`} style={{ padding: '10px 12px', marginBottom: 12 }}>
                <strong>Nhận định NCB tái tục: </strong>
                {lossMetrics.count === 0
                  ? `Hợp đồng không phát sinh bồi thường trong kỳ (0 vụ · Loss Ratio 0%) → Đủ điều kiện thưởng NCB (${ncbPct}%) & Auto-UW tái tục nối tiếp.`
                  : `Phát sinh ${lossMetrics.count} hồ sơ bồi thường với tổng chi phí ${fmtMoney(lossMetrics.incurred)} (đã chi trả ${fmtMoney(lossMetrics.paid)}, Loss Ratio ${lossMetrics.ratio}%) → Áp dụng hệ số NCB ${ncbPct > 0 ? `+${ncbPct}%` : `${ncbPct}%`}.`}
              </div>
            </div>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table data-no-row-detail="true">
                <thead>
                  <tr>
                    <th>Mã hồ sơ BT</th>
                    <th>Ngày sự cố</th>
                    <th>Gara / Xưởng</th>
                    <th className="right">Yêu cầu (FNOL)</th>
                    <th className="right">Duyệt ròng</th>
                    <th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {claims.map(c => (
                    <tr key={c.id} className="clickable" onClick={() => nav(`/claims/${c.id}`)}>
                      <td className="mono">
                        <button type="button" className="code-link" onClick={e => { e.stopPropagation(); nav(`/claims/${c.id}`) }}>{c.code}</button>
                      </td>
                      <td>{fmtDate(c.incidentDate)}</td>
                      <td>{c.garageName || '—'}</td>
                      <td className="right tnum">{fmtMoney(c.claimAmount)}</td>
                      <td className="right tnum"><b>{c.netApprovedAmount != null ? fmtMoney(c.netApprovedAmount) : fmtMoney(c.assessedAmount)}</b></td>
                      <td><Badge text={c.statusText} css={c.statusCss} /></td>
                    </tr>
                  ))}
                  {claims.length === 0 && (
                    <tr><td colSpan={6} className="muted">Không có hồ sơ bồi thường nào trên hợp đồng này — hồ sơ sạch 100%.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>

          {/* 3. CONTACT & REMINDER LOG */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">3. Nhật ký Liên hệ &amp; Nhắc Tái tục ({contactCount} lần)</h3>
              {lastOutcome && <Badge text={OUTCOME_LABELS[lastOutcome] || lastOutcome} css={lastOutcome === 'Lost' ? 'danger' : 'info'} />}
            </div>

            {lastContactNote && (
              <div className="ws-inline-panel" style={{ marginBottom: 12, padding: '10px 12px', background: '#f8fafc' }}>
                <div className="muted" style={{ fontSize: 11, fontWeight: 700, textTransform: 'uppercase' }}>
                  Ghi nhận gần nhất ({fmtDate(lastContactAt)})
                </div>
                <div style={{ marginTop: 4 }}>{lastContactNote}</div>
              </div>
            )}

            <form onSubmit={handleLogContact} className="form-grid" style={{ alignItems: 'end' }}>
              <div>
                <label>Kết quả liên hệ</label>
                <select value={contactOutcome} onChange={e => setContactOutcome(e.target.value)}>
                  <option value="Contacted">Đã gọi nhắc tái tục</option>
                  <option value="Quoted">Đã gửi báo giá NCB</option>
                  <option value="FollowUp">Hẹn gọi lại</option>
                  <option value="Lost">Khách từ chối / Bán xe</option>
                </select>
              </div>
              <div>
                <label>Nội dung trao đổi / Lịch hẹn</label>
                <input value={contactNote} onChange={e => setContactNote(e.target.value)} placeholder="VD: Khách xác nhận đồng ý tái tục trước hạn 5 ngày, chuyển khoản VCB..." />
              </div>
              <div>
                <button type="submit" className="btn ghost sm" disabled={contactBusy} style={{ width: '100%' }}>
                  {contactBusy ? 'Đang lưu...' : '+ Ghi nhận liên hệ'}
                </button>
              </div>
            </form>

            {relatedAudits.length > 0 && (
              <div className="table-wrap" style={{ marginTop: 14 }}>
                <table data-no-row-detail="true">
                  <thead>
                    <tr>
                      <th>Thời gian</th>
                      <th>Hành động</th>
                      <th>Người thực hiện</th>
                      <th>Nội dung ghi nhận</th>
                    </tr>
                  </thead>
                  <tbody>
                    {relatedAudits.slice(0, 10).map(a => (
                      <tr key={a.id}>
                        <td className="mono">{fmtDate(a.createdAt)}</td>
                        <td><Badge text={a.action} css="secondary" /></td>
                        <td>{a.actorName}</td>
                        <td>{a.summary}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </div>

        {/* RIGHT STICKY: RENEWAL OFFER CALCULATION & ONE-CLICK RENEW */}
        <aside style={{ display: 'flex', flexDirection: 'column', gap: 14, position: 'sticky', top: 72 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">Đề xuất Tái tục &amp; Cấp đơn 1-Click</h3>
              <Badge text={alreadyRenewed ? 'Đã cấp đơn' : 'Sẵn sàng tái tục'} css={alreadyRenewed ? 'success' : 'primary'} />
            </div>

            <div className="ws-breakdown">
              <div className="ws-breakdown-row">
                <span className="muted">Phí hợp đồng năm cũ</span>
                <strong className="tnum">{fmtMoney(oldPremium)}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Hệ số thưởng / phạt NCB</span>
                <strong className="tnum" style={{ color: ncbPct < 0 ? 'var(--ok)' : ncbPct > 0 ? 'var(--err)' : 'var(--text)' }}>
                  {ncbPct > 0 ? `+${ncbPct}%` : `${ncbPct}%`} ({fmtMoney(suggestedPremium - oldPremium)})
                </strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">Phí thuần ước tính (trước VAT)</span>
                <strong className="tnum">{fmtMoney(Math.round(Number(renewForm.premium || 0) / 1.1))}</strong>
              </div>
              <div className="ws-breakdown-row">
                <span className="muted">VAT 10% ước tính</span>
                <strong className="tnum">{fmtMoney(Number(renewForm.premium || 0) - Math.round(Number(renewForm.premium || 0) / 1.1))}</strong>
              </div>
              <div className="ws-breakdown-row total">
                <span>Phí tái tục đề xuất</span>
                <span className="tnum">{fmtMoney(renewForm.premium || suggestedPremium)}</span>
              </div>
            </div>

            {!alreadyRenewed ? (
              <form onSubmit={handleRenew} style={{ marginTop: 14, display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div>
                  <label>Hãng Bảo hiểm tái tục</label>
                  <select value={renewForm.insurerId} onChange={e => setRenewForm({ ...renewForm, insurerId: e.target.value })}>
                    {insurers.map(i => <option key={i.id} value={i.id}>{i.name} ({i.commissionRatePct}% HH)</option>)}
                  </select>
                </div>
                <div className="form-grid" style={{ gap: 10 }}>
                  <div><label>Hiệu lực từ</label><input type="date" value={renewForm.startDate} onChange={e => setRenewForm({ ...renewForm, startDate: e.target.value })} /></div>
                  <div><label>Hết hạn đến</label><input type="date" value={renewForm.endDate} onChange={e => setRenewForm({ ...renewForm, endDate: e.target.value })} /></div>
                  <div><label>STBH mới (₫)</label><input type="number" value={renewForm.sumInsured} onChange={e => setRenewForm({ ...renewForm, sumInsured: e.target.value })} /></div>
                  <div><label>Phí tái tục (₫)</label><input type="number" value={renewForm.premium} onChange={e => setRenewForm({ ...renewForm, premium: e.target.value })} /></div>
                </div>
                <div>
                  <label>Ghi chú tái tục</label>
                  <input value={renewForm.note} onChange={e => setRenewForm({ ...renewForm, note: e.target.value })} />
                </div>
                <label className="row" style={{ margin: 0, cursor: 'pointer', fontSize: 12.2 }}>
                  <input type="checkbox" checked={renewForm.autoApproveUw} onChange={e => setRenewForm({ ...renewForm, autoApproveUw: e.target.checked })} />
                  <span>Áp dụng Auto-UW nối tiếp (TNDS hoặc 0 vụ BT)</span>
                </label>
                <button type="submit" className="btn" disabled={renewBusy} style={{ width: '100%' }}>
                  {renewBusy ? 'Đang cấp đơn tái tục...' : '⚡ Tái tục 1-Click & Cấp đơn mới'}
                </button>
              </form>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8, marginTop: 14 }}>
                {targetNewPolicyId && (
                  <button type="button" className="btn success" onClick={() => nav(`/policies/${targetNewPolicyId}`)} style={{ width: '100%' }}>
                    Mở Hợp đồng Tái tục mới →
                  </button>
                )}
              </div>
            )}

            <button type="button" className="btn ghost" onClick={() => nav('/renewals')} style={{ width: '100%', marginTop: 8 }}>
              ← Quay lại Hàng đợi Tái tục
            </button>
          </div>
        </aside>
      </div>
    </div>
  )
}
