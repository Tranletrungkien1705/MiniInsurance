import React, { useEffect, useState } from 'react'
import { api, fmtMoney } from '../api'
import { EnterpriseBarChart, Icon } from '../components/EnterprisePrimitives'
import { Pagination } from '../components/Pagination'
import { Tt78XmlModal } from '../components/Tt78XmlModal'
import { Badge, ExportToolbar } from '../components/UiShared'

const BI_TABS = [
  { key: 'executive', label: 'Tổng quan BI & TT67' },
  { key: 'premium-revenue', label: '1. Doanh thu GWP/Earned' },
  { key: 'loss-ratio', label: '2. Loss Ratio & Rủi ro' },
  { key: 'commissions', label: '3. Hoa hồng TT67' },
  { key: 'aging-bordereaux', label: '4. Tuổi nợ AR & AP' },
  { key: 'renewals', label: '5. Phễu Tái tục' },
  { key: 'claims-sla', label: '6. Claims SLA & Gara' },
  { key: 'exceptions', label: '7. Fraud Watch & Audit' },
  { key: 'regulatory-tt67', label: '8. Định kỳ TT67 & TT78' }
]

export function ReportsPage({ notify }) {
  const [activeTab, setActiveTab] = useState('executive')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [insurerId, setInsurerId] = useState('')
  const [insurers, setInsurers] = useState([])
  const [report, setReport] = useState(null)
  const [biData, setBiData] = useState(null)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [xmlOpen, setXmlOpen] = useState(false)

  const queryParams = () => ({ from, to, insurerId })

  const load = () => {
    if (activeTab === 'executive') {
      api.commissionLossRatioReport(queryParams()).then(r => setReport(r.data)).catch(e => notify(false, e.message))
    } else {
      api.biReport(activeTab, queryParams()).then(r => { setBiData(r.data); setPage(1) }).catch(e => notify(false, e.message))
    }
  }

  useEffect(() => {
    api.insurers().then(r => setInsurers(Array.isArray(r.data) ? r.data : r.data.items || [])).catch(() => {})
  }, [])

  useEffect(() => { load() }, [activeTab])

  return (
    <>
      <div className="filter-bar" style={{ marginBottom: 10 }}>
        <div className="row" style={{ flex: 1, gap: 6 }}>
          {BI_TABS.map(t => (
            <button key={t.key} type="button" className={`btn xs ${activeTab === t.key ? '' : 'ghost'}`} onClick={() => setActiveTab(t.key)}>
              {t.label}
            </button>
          ))}
        </div>
      </div>

      <div className="filter-bar">
        <div className="f-item" style={{ maxWidth: 170 }}><label>Hiệu lực từ ngày</label><input type="date" value={from} onChange={e => setFrom(e.target.value)} /></div>
        <div className="f-item" style={{ maxWidth: 170 }}><label>Đến ngày</label><input type="date" value={to} onChange={e => setTo(e.target.value)} /></div>
        <div className="f-item" style={{ maxWidth: 220 }}>
          <label>Đối tác Bảo hiểm</label>
          <select value={insurerId} onChange={e => setInsurerId(e.target.value)}>
            <option value="">Tất cả Hãng BH</option>
            {insurers.map(i => <option key={i.id} value={i.id}>{i.code} — {i.name}</option>)}
          </select>
        </div>
        <button type="button" className="btn sm" onClick={load}>Áp dụng bộ lọc</button>
        <button type="button" className="btn ghost sm" onClick={() => setXmlOpen(true)}>XML TT78 / Hilo</button>
      </div>

      {activeTab === 'executive' ? (
        !report ? <div className="card"><span className="muted">Đang tổng hợp báo cáo BI...</span></div> : (
          <ExecutiveReportView report={report} queryParams={queryParams} notify={notify} onOpenXml={() => setXmlOpen(true)} />
        )
      ) : (
        !biData ? <div className="card"><span className="muted">Đang tải phân tích BI...</span></div> : (
          <DynamicBiView
            data={biData}
            page={page}
            pageSize={pageSize}
            setPage={setPage}
            setPageSize={setPageSize}
            queryParams={queryParams}
            notify={notify}
            onOpenXml={() => setXmlOpen(true)}
          />
        )
      )}

      {xmlOpen && <Tt78XmlModal receiptId={0} onClose={() => setXmlOpen(false)} notify={notify} />}
    </>
  )
}

function DynamicBiView({ data, page, pageSize, setPage, setPageSize, queryParams, notify, onOpenXml }) {
  const rows = data.rows || []
  const total = rows.length
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  const safePage = Math.min(Math.max(1, page), totalPages)
  const slice = rows.slice((safePage - 1) * pageSize, safePage * pageSize)

  return (
    <>
      <ExportToolbar
        title={data.title}
        subtitle={data.subtitle}
        onNotify={notify}
        onExcel={() => api.exportBiXlsx(data.reportKey, queryParams())}
        onPdf={() => api.exportBiPdf(data.reportKey, queryParams())}
      >
        <button type="button" className="btn ghost sm" onClick={onOpenXml}>XML TT78 / Hilo</button>
      </ExportToolbar>

      <div className="kpi-grid">
        {(data.kpis || []).map((k, idx) => (
          <div className="kpi" key={idx}>
            <div className="kpi-top"><span className="kpi-label">{k.label}</span><div className="kpi-icon"><Icon name="barChart" /></div></div>
            <div className="kpi-val" style={{ color: k.tone === 'err' ? 'var(--err)' : k.tone === 'ok' ? 'var(--ok)' : k.tone === 'warn' ? 'var(--warn)' : undefined }}>{k.value}</div>
            <div className="kpi-sub">{k.sub}</div>
          </div>
        ))}
      </div>

      {data.chart?.length > 0 && (
        <div className="card">
          <div className="card-header"><h3 className="card-title">Biểu đồ trực quan theo {data.title}</h3></div>
          <EnterpriseBarChart data={data.chart.map(c => ({ label: c.item1 ?? c.label, value: Number(c.item2 ?? c.value), color: c.item3 ?? c.color }))} />
        </div>
      )}

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                {(data.columns || []).map(c => <th key={c.key} className={c.align === 'right' ? 'right' : ''}>{c.label}</th>)}
              </tr>
            </thead>
            <tbody>
              {slice.map((row, idx) => (
                <tr key={idx}>
                  {(data.columns || []).map(c => {
                    const v = row[c.key]
                    const isNum = typeof v === 'number'
                    return (
                      <td key={c.key} className={c.align === 'right' ? 'right tnum' : ''}>
                        {isNum && Math.abs(v) >= 1000 && !c.key.toLowerCase().includes('year') ? fmtMoney(v) : (v ?? '—')}
                      </td>
                    )
                  })}
                </tr>
              ))}
              {slice.length === 0 && <tr><td colSpan={Math.max(1, data.columns?.length || 1)} className="muted">Không có dữ liệu trong kỳ lọc.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination page={safePage} pageSize={pageSize} total={total} totalPages={totalPages} onPageChange={setPage} onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>
    </>
  )
}

function ExecutiveReportView({ report, queryParams, notify, onOpenXml }) {
  const lossBars = report.byInsurer.map(b => ({ label: b.code, value: Number(b.lossRatioPct), color: b.highLossAlert ? '#dc2626' : '#0f766e' }))
  const marginBars = report.byInsurer.map(b => ({ label: b.code, value: Number((Number(b.netBrokerageMargin) / 1_000_000).toFixed(1)), color: '#0284c7' }))

  return (
    <>
      <ExportToolbar
        title="Báo cáo BI Hoa hồng Môi giới (TT67/2023) &amp; Tỷ lệ Bồi thường (Loss Ratio)"
        subtitle={`Ngưỡng cảnh báo đỏ: Loss Ratio > 65% · Trần hoa hồng TT67: <= ${report.tt67CapMaxPct}%`}
        onNotify={notify}
        onExcel={() => api.exportCommissionLossRatioWorkbook(queryParams())}
        onPdf={() => api.exportCommissionLossRatioPdf(queryParams())}
      >
        <button type="button" className="btn ghost sm" onClick={onOpenXml}>XML TT78 / Hilo</button>
      </ExportToolbar>

      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Phí gộp cấp đơn (GWP)</span><div className="kpi-icon"><Icon name="shield" /></div></div>
          <div className="kpi-val">{fmtMoney(report.gwp)}</div>
          <div className="kpi-sub">Earned: {fmtMoney(report.earnedPremium)} · Thực thu: {fmtMoney(report.collectedPremium)}</div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Bồi thường phát sinh</span><div className="kpi-icon"><Icon name="alert" /></div></div>
          <div className="kpi-val" style={{ color: 'var(--warn)' }}>{fmtMoney(report.incurredClaims)}</div>
          <div className="kpi-sub">Đã chi trả UNC: {fmtMoney(report.paidClaims)}</div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Loss Ratio danh mục</span><div className="kpi-icon"><Icon name="barChart" /></div></div>
          <div className="kpi-val" style={{ color: report.portfolioLossRatioPct > 65 ? 'var(--err)' : 'var(--ok)' }}>{report.portfolioLossRatioPct}%</div>
          <div className="kpi-sub">{report.highLossAlertCount > 0 ? `${report.highLossAlertCount} hãng vượt ngưỡng > 65%` : 'Tất cả hãng trong ngưỡng an toàn'}</div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Hoa hồng &amp; Biên ròng</span><div className="kpi-icon"><Icon name="fileCheck" /></div></div>
          <div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(report.netBrokerageMargin)}</div>
          <div className="kpi-sub">Gộp: {fmtMoney(report.grossCommission)} · Chi TVV: {fmtMoney(report.agentShareCommission)}</div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Giữ chân Tái tục &amp; SLA</span><div className="kpi-icon"><Icon name="refresh" /></div></div>
          <div className="kpi-val">{report.renewalRetentionPct}% <span className="muted" style={{ fontSize: 13 }}>/ SLA {report.claimsSlaOnTimePct}%</span></div>
          <div className="kpi-sub">Thời gian xử lý BT TB: {report.avgSettlementDays} ngày</div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header"><h3 className="card-title">Tỷ lệ Bồi thường (Loss Ratio %) theo Hãng BH</h3><span className="muted">Cảnh báo đỏ &gt; 65%</span></div>
          <EnterpriseBarChart data={lossBars} suffix="%" thresholdLine={65} />
        </div>
        <div className="card">
          <div className="card-header"><h3 className="card-title">Biên Hoa hồng Môi giới ròng (Triệu VNĐ)</h3><span className="muted">Sau chia TVV 40%</span></div>
          <EnterpriseBarChart data={marginBars} suffix="M" color="#0284c7" />
        </div>
      </div>

      <div className="card" style={{ padding: 0 }}>
        <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
          <h3 className="card-title">Chi tiết Hiệu quả Khai thác, Loss Ratio &amp; Hoa hồng theo Hãng Bảo hiểm</h3>
          <span className="muted">Chuẩn Thông tư 67/2023/TT-BTC</span>
        </div>
        <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
          <table>
            <thead>
              <tr>
                <th>Hãng BH</th><th className="right">Số HĐ</th><th className="right">GWP</th><th className="right">Earned Premium</th>
                <th className="right">Incurred Claims</th><th className="right">Loss Ratio</th><th className="right">HH (%)</th>
                <th>Trần TT67</th><th className="right">Hoa hồng Gộp</th><th className="right">Biên ròng Môi giới</th>
              </tr>
            </thead>
            <tbody>
              {report.byInsurer.map(b => (
                <tr key={b.insurerId} className={b.highLossAlert ? 'alert-row' : ''}>
                  <td><b>{b.code}</b> — {b.name}</td>
                  <td className="right tnum">{b.policyCount} ({b.activeCount} HL)</td>
                  <td className="right tnum">{fmtMoney(b.gwp)}</td>
                  <td className="right tnum">{fmtMoney(b.earnedPremium)}</td>
                  <td className="right tnum">{fmtMoney(b.incurredClaims)}</td>
                  <td className="right tnum"><span className={`badge ${b.highLossAlert ? 'danger' : 'success'}`}>{b.lossRatioPct}% {b.highLossAlert ? '⚠ >65%' : ''}</span></td>
                  <td className="right tnum">{b.commissionRatePct}%</td>
                  <td><Badge text={b.tt67Compliant ? 'Đạt TT67' : 'Vượt trần'} css={b.tt67Compliant ? 'success' : 'danger'} /></td>
                  <td className="right tnum">{fmtMoney(b.grossCommission)}</td>
                  <td className="right tnum"><b>{fmtMoney(b.netBrokerageMargin)}</b></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}
