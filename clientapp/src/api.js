const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  const data = text ? JSON.parse(text) : null
  if (!res.ok) throw new Error(data?.error || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

async function downloadBlob(path, fallbackFilename) {
  const res = await fetch(base + path, { credentials: 'same-origin' })
  if (!res.ok) {
    let msg = `Lỗi tải tệp (${res.status})`
    try {
      const data = await res.json()
      if (data?.error) msg = data.error
    } catch {}
    throw new Error(msg)
  }
  const blob = await res.blob()
  const disp = res.headers.get('Content-Disposition') || ''
  const match = disp.match(/filename\*?=(?:UTF-8'')?["']?([^;"'\n]+)["']?/i)
  const filename = match ? decodeURIComponent(match[1]) : fallbackFilename
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export const api = {
  dashboard: () => req('/dashboard'),
  calcPremium: (type, sumInsured, vehicleYear = 2026, termMonths = 12) =>
    req(`/calculate-premium?type=${type}&sumInsured=${sumInsured}&vehicleYear=${vehicleYear}&termMonths=${termMonths}`),
  insurers: () => req('/insurers'),
  createInsurer: (b) => req('/insurers', { method: 'POST', body: b }),
  policies: (status, q) => req(`/policies?${status != null ? `status=${status}&` : ''}${q ? `q=${encodeURIComponent(q)}` : ''}`),
  policy: (id) => req(`/policies/${id}`),
  createPolicy: (b) => req('/policies', { method: 'POST', body: b }),
  underwrite: (id, b) => req(`/policies/${id}/underwrite`, { method: 'POST', body: b }),
  receipt: (id, b) => req(`/policies/${id}/receipt`, { method: 'POST', body: b }),
  cancel: (id) => req(`/policies/${id}/cancel`, { method: 'POST' }),
  claims: (status, q) => req(`/claims?${status != null ? `status=${status}&` : ''}${q ? `q=${encodeURIComponent(q)}` : ''}`),
  fileClaim: (id, b) => req(`/policies/${id}/claims`, { method: 'POST', body: b }),
  assessClaim: (cid, b) => req(`/claims/${cid}/assess`, { method: 'POST', body: b }),
  payoutClaim: (cid, b) => req(`/claims/${cid}/payout`, { method: 'POST', body: b || {} }),
  claimStatus: (cid, status) => req(`/claims/${cid}/status`, { method: 'POST', body: { status } }),
  exportWorkbook: () => downloadBlob('/export/insurance.xlsx', 'MiniInsurance.xlsx'),
  exportSummaryPdf: () => downloadBlob('/export/insurance.pdf', 'MiniInsurance_BaoCao.pdf'),
  exportPolicyCertificate: (id, code) => downloadBlob(`/export/policies/${id}/certificate.pdf`, `GiayChungNhan_${code || id}.pdf`),
  exportClaimAssessment: (id, code) => downloadBlob(`/export/claims/${id}/assessment.pdf`, `BienBanGiamDinh_${code || id}.pdf`)
}

export const fmtMoney = (n) => Number(n ?? 0).toLocaleString('vi-VN') + ' ₫'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const TYPES = ['TNDS bắt buộc', 'Vật chất thân vỏ', 'Tai nạn người ngồi']
export const STATUS = ['Chờ đóng phí', 'Hiệu lực', 'Hết hạn', 'Đã hủy']
export const CLAIMS = ['Đã khai báo', 'Đã duyệt', 'Từ chối', 'Đã chi trả']
