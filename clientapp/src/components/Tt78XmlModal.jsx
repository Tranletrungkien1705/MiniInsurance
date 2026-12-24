import React, { useEffect, useState } from 'react'
import { api, fmtMoney } from '../api'
import { Badge, Modal } from './UiShared'

export function Tt78XmlModal({ receiptId = 0, onClose, notify }) {
  const [data, setData] = useState(null)

  useEffect(() => {
    api.tt78Xml(receiptId)
      .then(r => setData(r.data))
      .catch(e => notify?.(false, e.message))
  }, [receiptId])

  return (
    <Modal
      title={`Hóa đơn điện tử Thông tư 78/2021 (XML 2.1.0)`}
      onClose={onClose}
      top
      foot={
        <>
          <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>
          <button type="button" className="btn ghost sm" onClick={() => api.downloadTt78Xml(receiptId).catch(e => notify?.(false, e.message))}>
            Tải xuống tệp .XML
          </button>
        </>
      }
    >
      {!data ? (
        <span className="muted">Đang khởi tạo XML chuẩn TT78 2.1.0...</span>
      ) : (
        <>
          <div className="dl">
            <div className="dl-item"><span className="k">Ký hiệu / Số HĐĐT</span><span className="v mono">{data.serialNo} · {data.invoiceNo}</span></div>
            <div className="dl-item"><span className="k">Mã tra cứu nội bộ</span><span className="v mono">{data.lookupCode}</span></div>
            <div className="dl-item"><span className="k">Tổng thanh toán</span><span className="v tnum"><b>{fmtMoney(data.amount)}</b></span></div>
            <div className="dl-item"><span className="k">Bằng chữ (&lt;TgTTTBChu&gt;)</span><span className="v">{data.amountInWords}</span></div>
          </div>

          <div className="section-h">Kiểm định 12 tiêu chí TT78/2021</div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(260px, 1fr))', gap: 6, marginBottom: 12 }}>
            {(data.checks || []).map(c => (
              <div key={c.code} style={{ border: '1px solid var(--border)', borderRadius: 7, padding: '6px 9px', background: c.passed ? 'var(--ok-bg)' : 'var(--err-bg)', fontSize: 12 }}>
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <b>{c.code}</b>
                  <Badge text={c.passed ? 'Đạt' : 'Chưa có'} css={c.passed ? 'success' : 'danger'} />
                </div>
                <div style={{ marginTop: 2 }}>{c.name}</div>
                <div className="muted">{c.detail}</div>
              </div>
            ))}
          </div>

          <div className="section-h">Nội dung XML TT78 2.1.0 (chưa ký, chưa gửi cơ quan thuế)</div>
          <pre className="mono" style={{ background: '#0f172a', color: '#e2e8f0', padding: 12, borderRadius: 8, maxHeight: 220, overflow: 'auto', fontSize: 11.2, lineHeight: 1.45, margin: 0 }}>
            {data.xmlContent}
          </pre>
        </>
      )}
    </Modal>
  )
}
