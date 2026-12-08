import React, { useEffect, useState } from 'react'
import { api, fmtMoney } from '../api'
import { EnterpriseBarChart, Icon } from '../components/EnterprisePrimitives'
import { Badge, ExportToolbar } from '../components/UiShared'

export function ReportsPage({ notify }) {
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [insurerId, setInsurerId] = useState('')
  const [insurers, setInsurers] = useState([])
  const [report, setReport] = useState(null)

  const queryParams = () => ({ from, to, insurerId })

  const load = () => {
    api.commissionLossRatioReport(queryParams())
      .then(r => setReport(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => {
    api.insurers().then(r => setInsurers(Array.isArray(r.data) ? r.data : r.data.items || [])).catch(() => {})
    load()
  }, [])

  if (!report) return <div className="card"><span className="muted">Đang tổng hợp báo cáo BI...</span></div>

  const lossBars = report.byInsurer.map(b => ({
    label: b.code,
    value: Number(b.lossRatioPct),
    color: b.highLossAlert ? '#dc2626' : '#0f766e'
  }))

  const marginBars = report.byInsurer.map(b => ({
    label: b.code,
    value: Number((Number(b.netBrokerageMargin) / 1_000_000).toFixed(1)),
    color: '#0284c7'
  }))

  return (
    <>
      <div className="filter-bar">
        <div className="f-item" style={{ maxWidth: 180 }}><label>Hiệu lực từ ngày</label><input type="date" value={from} onChange={e => setFrom(e.target.value)} /></div>
        <div className="f-item" style={{ maxWidth: 180 }}><label>Đến ngày</label><input type="date" value={to} onChange={e => setTo(e.target.value)} /></div>
        <div className="f-item" style={{ maxWidth: 230 }}>
          <label>Đối tác Bảo hiểm</label>
          <select value={insurerId} onChange={e => setInsurerId(e.target.value)}>
            <option value="">Tất cả Hãng BH</option>
            {insurers.map(i => <option key={i.id} value={i.id}>{i.code} — {i.name}</option>)}
          </select>
        </div>
        <button type="button" className="btn sm" onClick={load}>Áp dụng bộ lọc</button>
      </div>

      <ExportToolbar
        title="Báo cáo BI Hoa hồng Môi giới (TT67/2023) &amp; Tỷ lệ Bồi thường (Loss Ratio)"
        subtitle={`Ngưỡng cảnh báo đỏ: Loss Ratio > 65% · Trần hoa hồng TT67: <= ${report.tt67CapMaxPct}%`}
        onNotify={notify}
        onExcel={() => api.exportCommissionLossRatioWorkbook(queryParams())}
        onPdf={() => api.exportCommissionLossRatioPdf(queryParams())}
      />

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
                <th>Hãng BH</th>
                <th className="right">Số HĐ</th>
                <th className="right">GWP</th>
                <th className="right">Earned Premium</th>
                <th className="right">Incurred Claims</th>
                <th className="right">Loss Ratio</th>
                <th className="right">HH (%)</th>
                <th>Trần TT67</th>
                <th className="right">Hoa hồng Gộp</th>
                <th className="right">Biên ròng Môi giới</th>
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
                  <td className="right tnum">
                    <span className={`badge ${b.highLossAlert ? 'danger' : 'success'}`}>
                      {b.lossRatioPct}% {b.highLossAlert ? '⚠ >65%' : ''}
                    </span>
                  </td>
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

      {report.highRiskAlerts.length > 0 && (
        <div className="card" style={{ padding: 0 }}>
          <div className="card-header" style={{ padding: '14px 18px', marginBottom: 0 }}>
            <h3 className="card-title" style={{ color: 'var(--err)' }}>Cảnh báo Hợp đồng có Loss Ratio &gt; 65% ({report.highRiskAlerts.length})</h3>
            <span className="muted">Cần lưu ý điều chỉnh phí / khấu trừ khi tái tục</span>
          </div>
          <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
            <table>
              <thead><tr><th>Số HĐ</th><th>Khách hàng</th><th>Biển số</th><th>Hãng BH</th><th className="right">Phí thu</th><th className="right">Bồi thường</th><th className="right">Loss Ratio</th><th>Cảnh báo</th></tr></thead>
              <tbody>
                {report.highRiskAlerts.map(a => (
                  <tr key={a.policyId} className="alert-row">
                    <td className="mono"><b>{a.code}</b></td>
                    <td>{a.customerName}</td>
                    <td className="mono">{a.vehiclePlate}</td>
                    <td>{a.insurerName}</td>
                    <td className="right tnum">{fmtMoney(a.premium)}</td>
                    <td className="right tnum"><b>{fmtMoney(a.claimAmount)}</b></td>
                    <td className="right tnum"><Badge text={`${a.lossRatioPct}%`} css="danger" /></td>
                    <td>{a.note}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
    </>
  )
}
