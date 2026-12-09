import React, { useEffect, useRef } from 'react'
import { api } from '../api'
import { Icon } from './EnterprisePrimitives'
import { useVinaPageExport } from '../vinacore-ui/index.js'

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
  const downOnBackdrop = useRef(false)
  return (
    <div
      className="drawer-bg"
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <aside className="drawer" role="dialog">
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
  const downOnBackdrop = useRef(false)
  return (
    <div
      className={`modal-bg ${top ? 'top' : ''}`}
      onMouseDown={e => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={e => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className="modal">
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
  useVinaPageExport({
    title: title || 'Báo cáo MiniInsurance',
    onExportExcel: onExcel || (() => api.exportWorkbook()),
    onExportPdf: onPdf || (() => api.exportSummaryPdf())
  }, [title, onExcel, onPdf])

  return (
    <div className="sub-toolbar">
      <div>
        {title && <strong style={{ fontSize: 14 }}>{title}</strong>}
        {subtitle && <span className="muted" style={{ marginLeft: title ? 8 : 0 }}>{subtitle}</span>}
      </div>
      {children && <div className="row">{children}</div>}
    </div>
  )
}
