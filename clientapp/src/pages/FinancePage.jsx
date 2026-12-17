import React, { useEffect, useState } from 'react'
import { api, fmtDate, fmtMoney } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ExportToolbar, Modal } from '../components/UiShared'

export function FinancePage({ notify }) {
  const [tab, setTab] = useState('commissions')
  const [insurers, setInsurers] = useState([])
  const [insurerId, setInsurerId] = useState('')
  const [commPaged, setCommPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [bdxPaged, setBdxPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [genOpen, setGenOpen] = useState(false)
  const [genForm, setGenForm] = useState({ insurerId: '', from: new Date(Date.now() - 30 * 86400000).toISOString().slice(0, 10), to: new Date().toISOString().slice(0, 10), note: '' })

  useEffect(() => {
    api.insurers({ isActive: true }).then(r => {
      const list = Array.isArray(r.data) ? r.data : r.data.items || []
      setInsurers(list)
      if (list[0]) setGenForm(s => ({ ...s, insurerId: s.insurerId || list[0].id }))
    }).catch(() => {})
  }, [])

  const load = (p = page, ps = pageSize) => {
    if (tab === 'commissions') {
      api.commissions({ insurerId, page: p, pageSize: ps }).then(r => setCommPaged(r.data)).catch(e => notify(false, e.message))
    } else {
      api.bordereaux({ insurerId, page: p, pageSize: ps }).then(r => setBdxPaged(r.data)).catch(e => notify(false, e.message))
    }
  }

  useEffect(() => { load(page, pageSize) }, [tab, insurerId, page, pageSize])

  const syncComm = async () => {
    try {
      const r = await api.syncCommissions()
      notify(true, r.data.msg)
      load(1, pageSize)
    } catch (e) { notify(false, e.message) }
  }

  const settleComm = async (id) => {
    try {
      const r = await api.settleCommission(id)
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (e) { notify(false, e.message) }
  }

  const generateBdx = async () => {
    try {
      const r = await api.generateBordereau({ insurerId: Number(genForm.insurerId), from: genForm.from || null, to: genForm.to || null, note: genForm.note })
      setGenOpen(false)
      notify(true, r.data.msg)
      load(1, pageSize)
    } catch (e) { notify(false, e.message) }
  }

  const advanceBdx = async (b, nextStatus) => {
    try {
      const r = await api.advanceBordereau(b.id, { status: nextStatus })
      notify(true, r.data.msg)
      load(page, pageSize)
    } catch (e) { notify(false, e.message) }
  }

  return (
    <>
      <div className="filter-bar">
        <div className="row" style={{ flex: 1 }}>
          <button type="button" className={`btn sm ${tab === 'commissions' ? '' : 'ghost'}`} onClick={() => { setTab('commissions'); setPage(1) }}>
            1. Sổ cái Hoa hồng TT67 &amp; Clawback
          </button>
          <button type="button" className={`btn sm ${tab === 'bordereaux' ? '' : 'ghost'}`} onClick={() => { setTab('bordereaux'); setPage(1) }}>
            2. Bảng kê Nộp phí Hãng BH (Bordereaux)
          </button>
        </div>
        <div className="f-item" style={{ maxWidth: 220 }}>
          <label>Lọc Hãng BH</label>
          <select value={insurerId} onChange={e => { setPage(1); setInsurerId(e.target.value) }}>
            <option value="">Tất cả Hãng BH</option>
            {insurers.map(i => <option key={i.id} value={i.id}>{i.code} — {i.name}</option>)}
          </select>
        </div>
        {tab === 'commissions'
          ? <button type="button" className="btn ghost sm" onClick={syncComm}>Đồng bộ Hoa hồng</button>
          : <button type="button" className="btn sm" onClick={() => setGenOpen(true)}>+ Tạo Bảng kê Bordereau</button>}
      </div>

      {tab === 'commissions' ? (
        <>
          <ExportToolbar
            title="Sổ cái Hoa hồng Môi giới (TT67/2023) & Thu hồi Clawback"
            subtitle="Accrued -> Payable -> Settled / ClawedBack"
            onNotify={notify}
            onExcel={() => api.exportCommissionsXlsx({ insurerId })}
            onPdf={() => api.exportCommissionsPdf({ insurerId })}
          />
          <div className="card" style={{ padding: 0 }}>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã bút toán</th><th>Hợp đồng</th><th>Hãng BH</th><th className="right">Phí thuần</th>
                    <th className="right">Hoa hồng Gộp</th><th className="right">Chi TVV</th><th className="right">Clawback</th><th className="right">Biên ròng</th><th>Trạng thái</th><th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {commPaged.items.map(l => (
                    <tr key={l.id}>
                      <td className="mono"><b>{l.code}</b></td>
                      <td><b className="mono">{l.policyCode}</b><div className="muted">{l.customerName}</div></td>
                      <td>{l.insurerName}</td>
                      <td className="right tnum">{fmtMoney(l.netPremiumBase)}</td>
                      <td className="right tnum">{fmtMoney(l.grossCommissionAmount)}</td>
                      <td className="right tnum">{fmtMoney(l.agentShareAmount)}</td>
                      <td className="right tnum" style={{ color: l.clawbackAmount > 0 ? 'var(--err)' : undefined }}>{fmtMoney(l.clawbackAmount)}</td>
                      <td className="right tnum"><b>{fmtMoney(l.netMargin)}</b></td>
                      <td><Badge text={l.status} css={l.status === 'Settled' ? 'success' : l.status === 'ClawedBack' ? 'danger' : 'warning'} /></td>
                      <td>{l.status === 'Payable' || l.status === 'Accrued' ? <button type="button" className="btn xs" onClick={() => settleComm(l.id)}>Quyết toán</button> : '—'}</td>
                    </tr>
                  ))}
                  {commPaged.items.length === 0 && <tr><td colSpan={10} className="muted">Chưa có bút toán hoa hồng.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination page={commPaged.page} pageSize={commPaged.pageSize} total={commPaged.total} totalPages={commPaged.totalPages} onPageChange={setPage} onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      ) : (
        <>
          <ExportToolbar
            title="Bảng kê Đối soát Công nợ Nộp phí Hãng Bảo hiểm (Insurer Bordereaux)"
            subtitle="Tổng thu hộ - Hoa hồng giữ lại = Số tiền ròng chuyển trả Hãng BH"
            onNotify={notify}
            onExcel={() => api.exportCurrentTable(
              'xlsx',
              'Bảng kê Đối soát Công nợ Nộp phí Hãng Bảo hiểm',
              ['Mã Bảng kê', 'Hãng BH', 'Từ ngày', 'Đến ngày', 'Số HĐ', 'Tổng thu hộ', 'Hoa hồng giữ lại', 'Phải chuyển Hãng', 'Trạng thái'],
              (bdxPaged.items || []).map(b => [b.code, b.insurerName, fmtDate(b.periodFrom), fmtDate(b.periodTo), b.policyCount, Number(b.totalCollected || 0), Number(b.retainedCommission || 0), Number(b.netPayableToInsurer || 0), b.status]),
              'Bordereaux'
            )}
            onPdf={() => api.exportCurrentTable(
              'pdf',
              'BẢNG KÊ ĐỐI SOÁT CÔNG NỢ HÃNG BẢO HIỂM (BORDEREAUX)',
              ['Mã BK', 'Hãng BH', 'Kỳ đối soát', 'Số HĐ', 'Tổng thu hộ', 'HH giữ lại', 'Phải chuyển Hãng', 'Trạng thái'],
              (bdxPaged.items || []).map(b => [b.code, b.insurerName, `${fmtDate(b.periodFrom)} - ${fmtDate(b.periodTo)}`, String(b.policyCount), fmtMoney(b.totalCollected), fmtMoney(b.retainedCommission), fmtMoney(b.netPayableToInsurer), b.status])
            )}
          />
          <div className="card" style={{ padding: 0 }}>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã Bảng kê</th><th>Hãng BH</th><th>Kỳ đối soát</th><th className="right">Số HĐ</th>
                    <th className="right">Tổng thu hộ</th><th className="right">HH giữ lại</th><th className="right">Phải chuyển Hãng</th><th>Trạng thái</th><th>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {bdxPaged.items.map(b => (
                    <tr key={b.id}>
                      <td className="mono"><b>{b.code}</b></td>
                      <td><b>{b.insurerName}</b></td>
                      <td>{fmtDate(b.periodFrom)} → {fmtDate(b.periodTo)}</td>
                      <td className="right tnum">{b.policyCount}</td>
                      <td className="right tnum">{fmtMoney(b.totalCollected)}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(b.retainedCommission)}</td>
                      <td className="right tnum"><b>{fmtMoney(b.netPayableToInsurer)}</b></td>
                      <td><Badge text={b.status} css={b.status === 'Remitted' ? 'success' : b.status === 'Reconciled' ? 'primary' : 'warning'} /></td>
                      <td>
                        <div className="row" style={{ gap: 4 }}>
                          {b.status === 'Draft' && <button type="button" className="btn ghost xs" onClick={() => advanceBdx(b, 'SubmittedToInsurer')}>Gửi Hãng</button>}
                          {(b.status === 'SubmittedToInsurer' || b.status === 'Reconciled') && <button type="button" className="btn xs" onClick={() => advanceBdx(b, 'Remitted')}>Chuyển UNC</button>}
                          <button type="button" className="btn ghost xs" onClick={() => api.exportBordereauXlsx(b.id, b.code).catch(e => notify(false, e.message))}>Excel</button>
                          <button type="button" className="btn ghost xs" onClick={() => api.exportBordereauPdf(b.id, b.code).catch(e => notify(false, e.message))}>PDF</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                  {bdxPaged.items.length === 0 && <tr><td colSpan={9} className="muted">Chưa có bảng kê Bordereau.</td></tr>}
                </tbody>
              </table>
            </div>
            <Pagination page={bdxPaged.page} pageSize={bdxPaged.pageSize} total={bdxPaged.total} totalPages={bdxPaged.totalPages} onPageChange={setPage} onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
          </div>
        </>
      )}

      {genOpen && (
        <Modal title="Tạo Bảng kê Đối soát Công nợ Hãng BH (Bordereau)" onClose={() => setGenOpen(false)}
          foot={<><button type="button" className="btn gray sm" onClick={() => setGenOpen(false)}>Hủy</button><button type="button" className="btn sm" onClick={generateBdx}>Tạo Bảng kê</button></>}>
          <div className="form-grid">
            <div>
              <label>Hãng Bảo hiểm *</label>
              <select value={genForm.insurerId} onChange={e => setGenForm({ ...genForm, insurerId: e.target.value })}>
                {insurers.length === 0 && <option value="">-- Chưa có đối tác bảo hiểm --</option>}
                {insurers.map(i => <option key={i.id} value={i.id}>{i.code} — {i.name}</option>)}
              </select>
            </div>
            <div><label>Từ ngày</label><input type="date" value={genForm.from} onChange={e => setGenForm({ ...genForm, from: e.target.value })} /></div>
            <div><label>Đến ngày</label><input type="date" value={genForm.to} onChange={e => setGenForm({ ...genForm, to: e.target.value })} /></div>
            <div><label>Ghi chú kỳ đối soát</label><input value={genForm.note} onChange={e => setGenForm({ ...genForm, note: e.target.value })} /></div>
          </div>
        </Modal>
      )}
    </>
  )
}
