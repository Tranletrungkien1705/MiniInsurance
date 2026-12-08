import React from 'react'
import { api } from '../api'
import { Icon } from './EnterprisePrimitives'

export function Badge({ text, css }) {
  return <span className={`badge ${css || 'secondary'}`}>{text}</span>
}

export function Flash({ msg, onClose }) {
  if (!msg) return null
  return (
    <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>
      <span>{msg.text}</span>
      {onClose && <button type="button" className="btn xs gray" onClick={onClose}>Đóng</button>}
    </div>
  )
}

export function Toast({ toast, onClose }) {
  if (!toast) return null
  return (
    <div className={`toast-float ${toast.ok ? 'ok' : 'err'}`} role="status">
      <span>{toast.text}</span>
      <button type="button" className="btn xs gray" onClick={onClose}>✕</button>
    </div>
  )
}

export function Drawer({ title, onClose, foot, children }) {
  return (
    <div className="drawer-bg" onClick={onClose}>
      <aside className="drawer" role="dialog" onClick={e => e.stopPropagation()}>
        <div className="drawer-head">
          <h2>{title}</h2>
          <button type="button" className="btn xs gray" onClick={onClose}>Đóng</button>
        </div>
        <div className="drawer-body">{children}</div>
        <div className="drawer-foot">{foot || <button type="button" className="btn gray sm" onClick={onClose}>Đóng</button>}</div>
      </aside>
    </div>
  )
}

export function Modal({ title, onClose, foot, children, top = false }) {
  return (
    <div className={`modal-bg ${top ? 'top' : ''}`} onClick={onClose}>
      <div className="modal" onClick={e => e.stopPropagation()}>
        <div className="modal-head">
          <h2>{title}</h2>
          <button type="button" className="btn xs gray" onClick={onClose}>Đóng</button>
        </div>
        <div className="modal-body">{children}</div>
        {foot && <div className="modal-foot">{foot}</div>}
      </div>
    </div>
  )
}

export function ConfirmModal({ title, message, confirmText = 'Xác nhận xóa', danger = true, onConfirm, onCancel }) {
  return (
    <Modal title={title} onClose={onCancel} top
      foot={<>
        <button type="button" className="btn gray sm" onClick={onCancel}>Hủy</button>
        <button type="button" className={`btn sm ${danger ? 'danger' : ''}`} onClick={onConfirm}>{confirmText}</button>
      </>}>
      <p style={{ margin: 0 }}>{message}</p>
    </Modal>
  )
}

export function ExportToolbar({ title, subtitle, onNotify, onExcel, onPdf, children }) {
  const runExcel = () => (onExcel ? onExcel() : api.exportWorkbook()).catch(e => onNotify?.(false, e.message))
  const runPdf = () => (onPdf ? onPdf() : api.exportSummaryPdf()).catch(e => onNotify?.(false, e.message))

  return (
    <div className="sub-toolbar">
      <div>
        {title && <strong style={{ fontSize: 14 }}>{title}</strong>}
        {subtitle && <span className="muted" style={{ marginLeft: title ? 8 : 0 }}>{subtitle}</span>}
      </div>
      <div className="row">
        {children}
        <button type="button" className="btn ghost sm" onClick={runExcel}>
          <Icon name="fileCheck" size={14} /><span>Xuất Excel (.xlsx)</span>
        </button>
        <button type="button" className="btn ghost sm" onClick={runPdf}>
          <Icon name="printer" size={14} /><span>In / Tải PDF</span>
        </button>
      </div>
    </div>
  )
}
