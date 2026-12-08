import React, { useEffect, useState } from 'react'
import { api, fmtMoney } from '../api'
import { Badge, Flash, Modal } from './UiShared'

export function Tt78XmlModal({ receiptId = 0, onClose, notify }) {
  const [data, setData] = useState(null)
  const [busy, setBusy] = useState(false)
  const [pushRes, setPushRes] = useState(null)

  useEffect(() => {
    api.tt78Xml(receiptId)
      .then(r => setData(r.data))
      .catch(e => notify?.(false, e.message))
  }, [receiptId])

  const pushHilo = async () => {
    setBusy(true)
    try {
      const r = await api.pushHiloUat(receiptId)
      setPushRes({ ok: true, text: `${r.data.hiloStatus} · Mã tra cứu: ${r.data.lookupCode} · Số HĐ: ${r.data.invoiceNo}` })
      notify?.(true, 'Đã đẩy kiểm thử XML TT78 2.1.0 sang Hilo CQT UAT thành công.')
    } catch (e) {
      setPushRes({ ok: false, text: e.message })
      notify?.(false, e.message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal
      title={`Hóa đơn điện tử Thông tư 78/2021 (XML 2.1.0 + XAdES-BES + Hilo)`}
      onClose={onClose}
      top
      foot={
        <>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
          <button type="button" className="btn ghost sm" onClick={() => api.downloadTt78Xml(receiptId).catch(e => notify?.(false, e.message))}>
            Tải xuống tệp .XML
          </button>
          <button type="button" className="btn sm" disabled={busy || !data} onClick={pushHilo}>
            {busy ? 'Đang gửi Hilo...' : 'Đẩy kiểm thử Hilo UAT'}
          </button>
        </>
      }
    >
      {!data ? (
        <span className="muted">Đang khởi tạo XML chuẩn TT78 2.1.0...</span>
      ) : (
        <>
          <Flash msg={pushRes} onClose={() => setPushRes(null)} />
          <div className="dl">
            <div className="dl-item"><span className="k">Ký hiệu / Số HĐĐT</span><span className="v mono">{data.serialNo} · {data.invoiceNo}</span></div>
            <div className="dl-item"><span className="k">Mã tra cứu Hilo</span><span className="v mono">{data.lookupCode}</span></div>
            <div className="dl-item"><span className="k">Tổng thanh toán</span><span className="v tnum"><b>{fmtMoney(data.amount)}</b></span></div>
            <div className="dl-item"><span className="k">Bằng chữ (&lt;TgTTTBChu&gt;)</span><span className="v">{data.amountInWords}</span></div>
          </div>

          <div className="section-h">Kiểm định 12 tiêu chí TT78/2021 &amp; XAdES-BES</div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 6, marginBottom: 12 }}>
            {(data.checks || []).map(c => (
              <div key={c.code} style={{ border: '1px solid var(--border)', borderRadius: 7, padding: '6px 9px', background: c.passed ? 'var(--ok-bg)' : 'var(--err-bg)', fontSize: 12 }}>
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <b>{c.code}</b>
                  <Badge text={c.passed ? 'Đạt' : 'Lỗi'} css={c.passed ? 'success' : 'danger'} />
                </div>
                <div style={{ marginTop: 2 }}>{c.name}</div>
                <div className="muted">{c.detail}</div>
              </div>
            ))}
          </div>

          <div className="section-h">Nội dung XML TT78 2.1.0 ký số XAdES-BES</div>
          <pre className="mono" style={{ background: '#0f172a', color: '#e2e8f0', padding: 12, borderRadius: 8, maxHeight: 220, overflow: 'auto', fontSize: 11.2, lineHeight: 1.45, margin: 0 }}>
            {data.xmlContent}
          </pre>
        </>
      )}
    </Modal>
  )
}
