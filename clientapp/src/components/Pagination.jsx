import React from 'react'

export function Pagination({ page, pageSize, total, totalPages, onPageChange, onPageSizeChange }) {
  const safeTotal = Number(total ?? 0)
  const safePages = Math.max(1, Number(totalPages ?? 1))
  const safePage = Math.min(Math.max(1, Number(page ?? 1)), safePages)

  return (
    <div className="pager-bar">
      <div className="pager-info">
        Trang <b>{safePage}</b> / <b>{safePages}</b> · Tổng <b>{safeTotal}</b> bản ghi
      </div>
      <div className="pager-controls">
        <label className="pager-size-label">
          <span>Hiển thị</span>
          <select
            value={pageSize}
            onChange={(e) => onPageSizeChange(Number(e.target.value))}
            aria-label="Số dòng mỗi trang"
          >
            <option value={15}>15 dòng/trang</option>
            <option value={25}>25 dòng/trang</option>
            <option value={50}>50 dòng/trang</option>
          </select>
        </label>
        <div className="pager-btns">
          <button type="button" className="btn ghost xs" disabled={safePage <= 1} onClick={() => onPageChange(1)}>«</button>
          <button type="button" className="btn ghost xs" disabled={safePage <= 1} onClick={() => onPageChange(safePage - 1)}>Trước</button>
          <button type="button" className="btn ghost xs" disabled={safePage >= safePages} onClick={() => onPageChange(safePage + 1)}>Sau</button>
          <button type="button" className="btn ghost xs" disabled={safePage >= safePages} onClick={() => onPageChange(safePages)}>»</button>
        </div>
      </div>
    </div>
  )
}
