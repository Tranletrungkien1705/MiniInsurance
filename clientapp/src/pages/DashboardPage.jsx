import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtMoney } from '../api'
import { Badge } from '../components/UiShared'
import { VinaScene } from '../scene/VinaScene.jsx'
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui/index.js'

const loadScene = () => import('../scene/umbrella.js')
const KINDS = ['TNDS bắt buộc', 'Vật chất thân vỏ', 'Tai nạn người ngồi', 'Hàng hóa vận chuyển']
const CLAIM_STEPS = [[0, 'Tiếp nhận'], [4, 'Giám định'], [5, 'Gara báo giá'], [1, 'Đã duyệt, chờ chi']]
const kindOf = (p) => (p.productCategory === 'MarineCargo' ? 3 : p.typeId)
const day = (v) => new Date(v).toLocaleDateString('vi-VN')

/** Một mảng số liệu tự tải: hỏng mảng nào báo ở mảng đó. */
function useFeed(call) {
  const [feed, setFeed] = useState({ data: null, error: '' })
  const reload = useCallback(() => {
    setFeed(f => ({ ...f, error: '' }))
    call().then(r => setFeed({ data: Array.isArray(r.data?.items) ? r.data.items : r.data, error: '' })).catch(e => setFeed(f => ({ ...f, error: e.message })))
  }, [call])
  useEffect(() => { reload() }, [reload])
  return { ...feed, reload }
}
const getPolicies = () => api.policies()
const getRenewals = () => api.renewals()
const getClaims = () => api.claims()

const Retry = ({ feed }) => feed.error ? <p className="um-err" role="alert">Chưa tải được: {feed.error} <button type="button" onClick={feed.reload}>Thử lại</button></p> : null
const Num = ({ v }) => v == null ? <i className="um-wait" aria-label="Đang tải" /> : v

export function DashboardPage() {
  const nav = useNavigate()
  const stats = useFeed(api.dashboard)
  const policies = useFeed(getPolicies)
  const renewals = useFeed(getRenewals)
  const claims = useFeed(getClaims)
  const d = stats.data

  useVinaPageExport({
    screenKey: 'ins-dashboard',
    title: 'Bảng điều hành Bảo hiểm MiniInsurance',
    onExportExcel: () => api.exportWorkbook(),
    onExportPdf: () => api.exportSummaryPdf()
  })

  const kinds = useMemo(() => {
    const live = (policies.data || []).filter(p => p.status === 1)
    return KINDS.map((_, i) => live.filter(p => kindOf(p) === i).length)
  }, [policies.data])
  const scene = useMemo(() => ({ kinds }), [kinds])
  const items = KINDS.map((label, i) => ({ label, note: policies.data ? `${kinds[i]} hợp đồng còn hiệu lực` : 'đang tải' }))
  const due = (renewals.data || []).filter(r => !r.alreadyRenewed && r.daysToExpiry >= 0).sort((a, b) => a.daysToExpiry - b.daysToExpiry)
  const uw = (policies.data || []).filter(p => p.underwritingStatus === 0 && p.status !== 3)
  const open = (claims.data || []).filter(c => CLAIM_STEPS.some(([s]) => s === c.status))
  const lateClaims = open.filter(c => c.slaDueAt && new Date(c.slaDueAt) < new Date())
  const asked = open.reduce((sum, c) => sum + (c.claimAmount || 0), 0)

  const insPipelineSteps = [
    {
      id: 'ins-b1',
      stepNo: 1,
      phase: 'input',
      title: 'Hồ sơ Chủ xe & Phương tiện VIN',
      subtitle: 'Thu thập KYC Chủ xe, Giấy đăng ký & Số khung VIN phương tiện',
      role: 'Tư vấn BH',
      count: d?.policies ?? 0,
      countLabel: 'hồ sơ',
      status: 'ok',
      route: '/masters/customers'
    },
    {
      id: 'ins-b2',
      stepNo: 2,
      phase: 'input',
      title: 'Định phí TNDS NĐ67 & Vật chất xe',
      subtitle: 'Tính phí TNDS bắt buộc NĐ 67/2023 & Vật chất xe đa hãng',
      role: 'Thẩm định',
      count: d?.motorCount ?? d?.policies ?? 0,
      countLabel: 'xe báo giá',
      status: 'ok',
      route: '/quotes',
      passLabel: 'Bước 3 · Thẩm định UW',
      passRoute: '/policies',
      failLabel: 'Bổ sung Hồ sơ Chủ xe',
      failRoute: '/masters/customers'
    },
    {
      id: 'ins-b3',
      stepNo: 3,
      phase: 'approve',
      title: 'Thẩm định Rủi ro (UW) & Cấp đơn',
      subtitle: 'Kiểm duyệt Underwriting (UW), cấp Giấy chứng nhận & Hợp đồng BH',
      role: 'Thẩm định',
      count: d?.pendingUw ?? 0,
      countLabel: 'chờ UW',
      status: (d?.pendingUw ?? 0) > 0 ? 'warn' : 'ok',
      route: '/policies',
      passLabel: 'Bước 4 · Thu phí & HĐĐT',
      passRoute: '/finance',
      failLabel: 'Điều chỉnh Báo giá',
      failRoute: '/quotes'
    },
    {
      id: 'ins-b4',
      stepNo: 4,
      phase: 'finance',
      title: 'Thu phí, Hoa hồng & HĐĐT TT78',
      subtitle: 'Đối soát thu phí đại lý, tính hoa hồng TT67 & phát hành HĐĐT TT78',
      role: 'Kế toán',
      count: d?.active ?? 0,
      countLabel: 'HĐ hiệu lực',
      status: 'ok',
      route: '/finance'
    },
    {
      id: 'ins-b5',
      stepNo: 5,
      phase: 'process',
      title: 'Sửa đổi Bổ sung / Tái tục T-30',
      subtitle: 'Xử lý SĐBS (biển số, STBH, ngân hàng) & tái tục trước hạn 30 ngày',
      role: 'CSKH',
      count: d?.expiringSoon ?? 0,
      countLabel: 'tái tục T-30',
      status: (d?.expiringSoon || 0) > 0 ? 'warn' : 'ok',
      route: '/renewals',
      passLabel: 'Cấp SĐBS / Gia hạn HĐ',
      passRoute: '/endorsements',
      failLabel: 'Đối soát Thanh toán',
      failRoute: '/finance'
    },
    {
      id: 'ins-b6',
      stepNo: 6,
      phase: 'approve',
      title: 'Tiếp nhận & Duyệt Bồi thường',
      subtitle: 'Tiếp nhận hồ sơ bồi thường, giám định Gara bảo lãnh, duyệt báo giá & chi trả',
      role: 'Bồi thường',
      count: d?.openClaims ?? 0,
      countLabel: 'HS mở',
      status: (d?.openClaims || 0) > 0 ? 'warn' : 'ok',
      route: '/claims',
      passLabel: 'Bước 7 · Bảng kê & Báo cáo',
      passRoute: '/reports',
      failLabel: 'Kiểm tra Gara Bảo lãnh',
      failRoute: '/masters/garages'
    },
    {
      id: 'ins-b7',
      stepNo: 7,
      phase: 'done',
      title: 'Bảng kê, Tỷ lệ bồi thường & Doanh thu',
      subtitle: 'Tổng hợp Bordereaux tái bảo hiểm, tỷ lệ bồi thường & 8 báo cáo TT67',
      role: 'Quản lý',
      count: 8,
      countLabel: 'báo cáo phân tích',
      status: 'ok',
      route: '/reports'
    }
  ]


  return (
    <div className="um" data-dash="cau-chuyen">
      <section className="um-top" aria-label="Hợp đồng còn hiệu lực">
        <div className="um-hero">
          <h1>Hợp đồng<br />còn hiệu lực</h1>
          <strong className="um-big"><Num v={d?.active} /></strong>
          <Retry feed={stats} />
          <dl>
            <div><dt>Phí thực thu tháng này</dt><dd><Num v={d && fmtMoney(d.premiumMonth)} /></dd></div>
            <div><dt>Tổng hợp đồng đã lập</dt><dd><Num v={d?.policies} /></dd></div>
          </dl>
          <div className="um-act">
            <button type="button" className="um-cta" onClick={() => nav('/policies/new')}>Lập hợp đồng mới</button>
            <button type="button" className="um-link" onClick={() => nav('/quotes')}>Báo giá xe</button>
          </div>
        </div>
        <VinaScene load={loadScene} data={scene} items={items} onPick={() => nav('/policies')} label="Hợp đồng còn hiệu lực theo loại" />
      </section>

      <section className="um-part" aria-label="Hợp đồng sắp hết hạn">
        <header><strong><Num v={renewals.data && due.length} /></strong><h2>hợp đồng hết hạn trong 60 ngày tới</h2><button type="button" className="um-link" onClick={() => nav('/renewals')}>Mở danh sách tái tục</button></header>
        <Retry feed={renewals} />
        {renewals.data && !due.length && <p className="um-none">Không có hợp đồng nào cần tái tục.</p>}
        <ol className="um-due">
          {due.slice(0, 6).map(r => (
            <li key={r.policyId} className={r.daysToExpiry <= 7 ? 'is-hot' : ''}>
              <button type="button" onClick={() => nav(`/renewals/${r.policyId}`)}>
                <time dateTime={r.endDate}>{r.daysToExpiry < 0 ? `Quá ${-r.daysToExpiry} ngày` : r.daysToExpiry === 0 ? 'Hôm nay' : `Còn ${r.daysToExpiry} ngày`}</time>
                <strong>{r.customerName}</strong><span>{r.vehiclePlate} · {r.typeText}</span><em>{fmtMoney(r.suggestedRenewalPremium)}</em>
              </button>
            </li>
          ))}
        </ol>
      </section>

      <section className="um-part um-claims" aria-label="Bồi thường đang xử lý">
        <header><strong><Num v={d?.openClaims} /></strong><h2>hồ sơ bồi thường đang xử lý</h2><button type="button" className="um-link" onClick={() => nav('/claims')}>Mở hồ sơ bồi thường</button></header>
        <Retry feed={claims} />
        <ol className="um-steps">
          {CLAIM_STEPS.map(([s, label]) => { const n = claims.data ? claims.data.filter(c => c.status === s).length : null; return <li key={s} className={n ? 'is-on' : ''}><b><Num v={n} /></b><span>{label}</span></li> })}
        </ol>
        {claims.data && <p className="um-line">Khách yêu cầu tổng cộng <b>{fmtMoney(asked)}</b>.{lateClaims.length > 0 && <> <button type="button" className="um-late" onClick={() => nav(`/claims/${lateClaims[0].id}`)}>{lateClaims.length} hồ sơ quá hạn xử lý, xem {lateClaims[0].code}</button></>}</p>}
      </section>

      <section className="um-part" aria-label="Chờ thẩm định">
        <header><strong><Num v={d?.pendingUw} /></strong><h2>hợp đồng chờ thẩm định</h2></header>
        {policies.data && !uw.length && <p className="um-none">Đã thẩm định hết.</p>}
        <ul className="um-uw">
          {uw.slice(0, 5).map(p => <li key={p.id}><button type="button" onClick={() => nav(`/policies/${p.id}`)}><strong>{p.customerName}</strong><span>{p.vehiclePlate} · {p.type}</span><em>{fmtMoney(p.premium)}</em></button></li>)}
        </ul>
      </section>

      <section className="um-part" aria-label="Hợp đồng mới nhất">
        <header><h2>Hợp đồng mới nhất</h2><button type="button" className="um-link" onClick={() => nav('/policies')}>Xem tất cả</button></header>
        <Retry feed={policies} />
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead><tr><th>Số HĐ</th><th>Khách hàng</th><th>Biển số, xe</th><th>Loại bảo hiểm</th><th>Hết hạn</th><th>Thẩm định</th><th className="right">Phí</th><th>Trạng thái</th></tr></thead>
            <tbody>
              {(policies.data || []).slice(0, 8).map(p => (
                <tr key={p.id} className="clickable" onClick={() => nav(`/policies/${p.id}`)}>
                  <td className="mono"><button type="button" className="code-link" onClick={e => { e.stopPropagation(); nav(`/policies/${p.id}`) }}>{p.code}</button></td>
                  <td><b>{p.customerName}</b></td>
                  <td><span className="mono">{p.vehiclePlate}</span> · {p.vehicleModel || '—'}</td>
                  <td>{p.type}</td>
                  <td>{day(p.endDate)}</td>
                  <td><span className={`badge ${p.underwritingStatus === 1 ? 'success' : p.underwritingStatus === 2 ? 'danger' : 'warning'}`}>{p.underwritingText}</span></td>
                  <td className="right tnum"><b>{fmtMoney(p.premium)}</b></td>
                  <td><Badge text={p.statusText} css={p.statusCss} /></td>
                </tr>
              ))}
              {!policies.data && !policies.error && <tr><td colSpan={8} className="muted">Đang tải hợp đồng...</td></tr>}
              {policies.data?.length === 0 && <tr><td colSpan={8} className="muted">Chưa có hợp đồng nào trong tổ chức hiện tại.</td></tr>}
            </tbody>
          </table>
        </div>
      </section>

      <VinaWorkflowMap
        title="Quy trình bảo hiểm ô tô, 7 bước"
        subtitle="Từ hồ sơ chủ xe đến bồi thường và báo cáo."
        steps={insPipelineSteps}
        activeStepId="ins-b1"
        onSelectStep={(step) => step?.route && nav(step.route)}
      />
    </div>
  )
}
