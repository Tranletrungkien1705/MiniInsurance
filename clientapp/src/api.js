import { openVinaPdfPreview } from './vinacore-ui/index.js'

const base = '/api/v1'

function getCookie(name) {
  const m = document.cookie.match(new RegExp('(?:^|; )' + name + '=([^;]*)'))
  return m ? decodeURIComponent(m[1]) : ''
}

export function getOrgKey() {
  return localStorage.getItem('miniins_org_key') || getCookie('org_key') || ''
}

export function setOrgKey(key) {
  if (key) localStorage.setItem('miniins_org_key', key)
  else localStorage.removeItem('miniins_org_key')
}

async function reqRaw(url, opts = {}) {
  const orgKey = getOrgKey()
  const headers = { 'Content-Type': 'application/json', ...(opts.headers || {}) }
  if (orgKey) headers['X-Api-Key'] = orgKey

  const res = await fetch(url, {
    credentials: 'same-origin',
    ...opts,
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = text }
  if (!res.ok) throw new Error(data?.error || data?.message || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

const req = (path, opts) => reqRaw(base + path, opts)

async function fetchBlob(path, fallbackFilename) {
  const orgKey = getOrgKey()
  const headers = orgKey ? { 'X-Api-Key': orgKey } : {}
  const res = await fetch(base + path, { credentials: 'same-origin', headers })
  if (!res.ok) {
    let msg = `Lỗi tải tệp (${res.status})`
    try {
      const data = await res.json()
      if (data?.error) msg = data.error
    } catch (err) {
      console.warn('[api.fetchBlob] Không đọc được JSON lỗi phản hồi:', err)
    }
    throw new Error(msg)
  }
  const blob = await res.blob()
  const disp = res.headers.get('Content-Disposition') || ''
  const match = disp.match(/filename\*?=(?:UTF-8'')?["']?([^;"'\n]+)["']?/i)
  const filename = match ? decodeURIComponent(match[1]) : fallbackFilename
  return { blob, filename }
}

async function downloadBlob(path, fallbackFilename) {
  const { blob, filename } = await fetchBlob(path, fallbackFilename)
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

async function previewPdfBlob(path, title, fallbackFilename) {
  const { blob, filename } = await fetchBlob(path, fallbackFilename)
  openVinaPdfPreview(blob, title, filename)
  return filename
}

function buildQs(params = {}) {
  const sp = new URLSearchParams()
  Object.entries(params).forEach(([k, v]) => {
    if (v !== null && v !== undefined && v !== '') sp.set(k, String(v))
  })
  const s = sp.toString()
  return s ? `?${s}` : ''
}

export const api = {
  dashboard: () => req('/dashboard'),
  calcPremium: (params) => {
    if (typeof params === 'object') return req(`/calculate-premium${buildQs(params)}`)
    return req(`/calculate-premium?type=${params}`)
  },

  // Orgs / Multi-Tenant
  orgs: (params) => req(`/orgs${buildQs(params)}`),
  // target: { orgId } hoặc { apiKey } (tổ chức vừa tạo). Server giữ lựa chọn trong cookie.
  switchOrg: async (target) => {
    const r = await req('/orgs/switch', { method: 'POST', body: target })
    setOrgKey('')
    return r
  },
  registerOrg: (b) => reqRaw('/api/orgs/register', { method: 'POST', body: b }),
  updateOrg: (id, b) => req(`/orgs/${id}`, { method: 'PUT', body: b }),
  deleteOrg: (id) => req(`/orgs/${id}`, { method: 'DELETE' }),
  exportOrgsXlsx: () => downloadBlob('/orgs/export.xlsx', 'ToChuc_ChiNhanh.xlsx'),
  exportOrgsPdf: () => downloadBlob('/orgs/export.pdf', 'ToChuc_ChiNhanh.pdf'),

  // Insurers
  insurers: (params) => req(`/insurers${buildQs(params)}`),
  createInsurer: (b) => req('/insurers', { method: 'POST', body: b }),
  updateInsurer: (id, b) => req(`/insurers/${id}`, { method: 'PUT', body: b }),
  deleteInsurer: (id) => req(`/insurers/${id}`, { method: 'DELETE' }),
  exportInsurersXlsx: (params) => downloadBlob(`/insurers/export.xlsx${buildQs(params)}`, 'DoiTacBaoHiem.xlsx'),
  exportInsurersPdf: (params) => downloadBlob(`/insurers/export.pdf${buildQs(params)}`, 'DoiTacBaoHiem.pdf'),

  // Quote Matrix & Vehicle Lookup & Verify Cert
  quoteMatrix: (b) => req('/quotes/calculate', { method: 'POST', body: b }),
  convertQuote: (b) => req('/quotes/convert', { method: 'POST', body: b }),
  vehicleLookup: (plateOrVin) => req(`/vehicles/lookup${buildQs({ plateOrVin })}`),
  verifyCert: (code, token) => reqRaw(`/api/public/verify-cert${buildQs({ code, token })}`),

  // Policies
  policies: (statusOrParams, q) => {
    if (statusOrParams && typeof statusOrParams === 'object')
      return req(`/policies${buildQs(statusOrParams)}`)
    return req(`/policies${buildQs({ status: statusOrParams, q })}`)
  },
  policy: (id) => req(`/policies/${id}`),
  createPolicy: (b) => req('/policies', { method: 'POST', body: b }),
  updatePolicy: (id, b) => req(`/policies/${id}`, { method: 'PUT', body: b }),
  deletePolicy: (id) => req(`/policies/${id}`, { method: 'DELETE' }),
  underwrite: (id, b) => req(`/policies/${id}/underwrite`, { method: 'POST', body: b }),
  receipt: (id, b) => req(`/policies/${id}/receipt`, { method: 'POST', body: b }),
  voidReceipt: (rid, b) => req(`/receipts/${rid}/void`, { method: 'POST', body: b || {} }),
  cancelPreview: (id) => req(`/policies/${id}/cancel-preview`),
  cancel: (id, b) => req(`/policies/${id}/cancel`, { method: 'POST', body: b || {} }),
  sweepExpired: () => req('/policies/sweep-expired', { method: 'POST' }),

  // Endorsements (SĐBS)
  endorsements: (params) => req(`/endorsements${buildQs(params)}`),
  endorsement: (id) => req(`/endorsements/${id}`),
  policyEndorsements: (policyId) => req(`/policies/${policyId}/endorsements`),
  createEndorsement: (policyId, b) => req(`/policies/${policyId}/endorsements`, { method: 'POST', body: b }),
  approveEndorsement: (eid, b) => req(`/endorsements/${eid}/approve`, { method: 'POST', body: b }),
  exportEndorsementPdf: (eid, code) => downloadBlob(`/export/endorsements/${eid}/appendix.pdf`, `PhuLucSDBS_${code || eid}.pdf`),
  previewEndorsementPdf: (eid, code) => previewPdfBlob(`/export/endorsements/${eid}/appendix.pdf`, `Phụ lục SĐBS ${code || `#${eid}`}`, `PhuLucSDBS_${code || eid}.pdf`),

  // Renewals
  renewals: (params) => req(`/renewals${buildQs(params)}`),
  renewPolicy: (id, b) => req(`/policies/${id}/renew`, { method: 'POST', body: b || {} }),
  logRenewalContact: (id, b) => req(`/policies/${id}/renewal-contact`, { method: 'POST', body: b }),
  exportRenewalsXlsx: (params) => downloadBlob(`/renewals/export.xlsx${buildQs(params)}`, 'HangDoiTaiTuc.xlsx'),
  exportRenewalsPdf: (params) => downloadBlob(`/renewals/export.pdf${buildQs(params)}`, 'HangDoiTaiTuc.pdf'),

  // Claims 5-stage + Subrogation + Guarantee PDF
  claims: (statusOrParams, q) => {
    if (statusOrParams && typeof statusOrParams === 'object')
      return req(`/claims${buildQs(statusOrParams)}`)
    return req(`/claims${buildQs({ status: statusOrParams, q })}`)
  },
  claim: (id) => req(`/claims/${id}`),
  fileClaim: (policyId, b) => req(`/policies/${policyId}/claims`, { method: 'POST', body: b }),
  updateClaim: (id, b) => req(`/claims/${id}`, { method: 'PUT', body: b }),
  claimPhotos: (id) => req(`/claims/${id}/photos`),
  saveClaimPhotos: (id, photos) => req(`/claims/${id}/photos`, { method: 'PUT', body: photos }),
  deleteClaim: (id) => req(`/claims/${id}`, { method: 'DELETE' }),
  surveyClaim: (cid, b) => req(`/claims/${cid}/survey`, { method: 'POST', body: b }),
  estimateClaim: (cid, b) => req(`/claims/${cid}/estimate`, { method: 'POST', body: b }),
  assessClaim: (cid, b) => req(`/claims/${cid}/assess`, { method: 'POST', body: b }),
  payoutClaim: (cid, b) => req(`/claims/${cid}/payout`, { method: 'POST', body: b || {} }),
  claimStatus: (cid, status) => req(`/claims/${cid}/status`, { method: 'POST', body: { status } }),
  subrogationClaim: (cid, b) => req(`/claims/${cid}/subrogation`, { method: 'POST', body: b }),
  exportClaimGuarantee: (id, code) => downloadBlob(`/export/claims/${id}/guarantee.pdf`, `BaoLanhSuaChua_${code || id}.pdf`),
  previewClaimGuarantee: (id, code) => previewPdfBlob(`/export/claims/${id}/guarantee.pdf`, `Thư Bảo lãnh Sửa chữa — ${code || `#${id}`}`, `BaoLanhSuaChua_${code || id}.pdf`),

  // Finance (Commissions & Bordereaux & TT78 XML)
  commissions: (params) => req(`/commissions${buildQs(params)}`),
  syncCommissions: () => req('/commissions/sync', { method: 'POST' }),
  settleCommission: (id) => req(`/commissions/${id}/settle`, { method: 'POST' }),
  exportCommissionsXlsx: (params) => downloadBlob(`/commissions/export.xlsx${buildQs(params)}`, 'SoCaiHoaHong_TT67.xlsx'),
  exportCommissionsPdf: (params) => downloadBlob(`/commissions/export.pdf${buildQs(params)}`, 'SoCaiHoaHong_TT67.pdf'),

  bordereaux: (params) => req(`/bordereaux${buildQs(params)}`),
  generateBordereau: (b) => req('/bordereaux/generate', { method: 'POST', body: b }),
  advanceBordereau: (id, b) => req(`/bordereaux/${id}/advance`, { method: 'POST', body: b }),
  exportBordereauXlsx: (id, code) => downloadBlob(`/export/bordereaux/${id}.xlsx`, `${code || id}.xlsx`),
  exportBordereauPdf: (id, code) => downloadBlob(`/export/bordereaux/${id}.pdf`, `${code || id}.pdf`),

  tt78Xml: (receiptId = 0) => req(`/invoices/${receiptId}/tt78-xml`),
  downloadTt78Xml: (receiptId = 0) => downloadBlob(`/invoices/${receiptId}/tt78-xml?download=true`, `TT78_${receiptId || 'latest'}.xml`),
  pushHiloUat: (receiptId = 0) => req(`/invoices/${receiptId}/hilo-push`, { method: 'POST' }),

  // 8 New Master Data endpoints + exports
  masterList: (resource, params) => req(`/masters/${resource}${buildQs(params)}`),
  masterCreate: (resource, b) => req(`/masters/${resource}`, { method: 'POST', body: b }),
  masterUpdate: (resource, id, b) => req(`/masters/${resource}/${id}`, { method: 'PUT', body: b }),
  masterDelete: (resource, id) => req(`/masters/${resource}/${id}`, { method: 'DELETE' }),
  exportMasterXlsx: (resource) => downloadBlob(`/masters/${resource}/export.xlsx`, `Master_${resource}.xlsx`),
  exportMasterPdf: (resource) => downloadBlob(`/masters/${resource}/export.pdf`, `Master_${resource}.pdf`),

  // BI Reports (Legacy + 8 Enterprise BI Tabs) & General Exports
  commissionLossRatioReport: (params) => req(`/reports/commission-loss-ratio${buildQs(params)}`),
  biReport: (key, params) => req(`/reports/bi/${key}${buildQs(params)}`),
  exportBiXlsx: (key, params) => downloadBlob(`/export/bi/${key}.xlsx${buildQs(params)}`, `MiniInsurance_BI_${key}.xlsx`),
  exportBiPdf: (key, params) => downloadBlob(`/export/bi/${key}.pdf${buildQs(params)}`, `MiniInsurance_BI_${key}.pdf`),
  exportWorkbook: () => downloadBlob('/export/insurance.xlsx', 'MiniInsurance.xlsx'),
  exportSummaryPdf: () => downloadBlob('/export/insurance.pdf', 'MiniInsurance_BaoCao.pdf'),
  exportPolicyCertificate: (id, code) => downloadBlob(`/export/policies/${id}/certificate.pdf`, `GiayChungNhan_${code || id}.pdf`),
  previewPolicyCertificate: (id, code) => previewPdfBlob(`/export/policies/${id}/certificate.pdf`, `Giấy chứng nhận Bảo hiểm A4 — ${code || `#${id}`}`, `GiayChungNhan_${code || id}.pdf`),
  exportClaimAssessment: (id, code) => downloadBlob(`/export/claims/${id}/assessment.pdf`, `BienBanGiamDinh_${code || id}.pdf`),
  previewClaimAssessment: (id, code) => previewPdfBlob(`/export/claims/${id}/assessment.pdf`, `Biên bản Giám định Bồi thường — ${code || `#${id}`}`, `BienBanGiamDinh_${code || id}.pdf`),
  exportCommissionLossRatioWorkbook: (params) => downloadBlob(`/export/commission-loss-ratio.xlsx${buildQs(params)}`, 'MiniInsurance_BI_HoaHong_LossRatio.xlsx'),
  exportCommissionLossRatioPdf: (params) => downloadBlob(`/export/commission-loss-ratio.pdf${buildQs(params)}`, 'MiniInsurance_BI_HoaHong_LossRatio.pdf'),
  exportCurrentTable: (kind, title, columns, rows, sheetName) => {
    const slug = String(title || 'miniinsurance-export')
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/đ/g, 'd')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/(^-|-$)/g, '')
    const path = kind === 'xlsx' ? '/export/table.xlsx' : '/export/table.pdf'
    const orgKey = getOrgKey()
    const headers = { 'Content-Type': 'application/json', ...(orgKey ? { 'X-Api-Key': orgKey } : {}) }
    return fetch(base + path, {
      method: 'POST',
      credentials: 'same-origin',
      headers,
      body: JSON.stringify({ title, columns, rows, sheetName })
    }).then(async (res) => {
      if (!res.ok) throw new Error(`Xuất tệp thất bại (${res.status})`)
      const blob = await res.blob()
      const url = URL.createObjectURL(blob)
      const a = document.createElement('a')
      a.href = url
      a.download = `${slug || 'miniinsurance-export'}.${kind}`
      document.body.appendChild(a)
      a.click()
      a.remove()
      setTimeout(() => URL.revokeObjectURL(url), 1000)
    })
  }
}

export const fmtMoney = (n) => Number(n ?? 0).toLocaleString('vi-VN') + ' ₫'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
export const fmtDateInput = (s) => s ? new Date(s).toISOString().slice(0, 10) : ''
export const TYPES = ['TNDS bắt buộc', 'Vật chất thân vỏ', 'Tai nạn người ngồi']
export const STATUS = ['Chờ đóng phí', 'Hiệu lực', 'Hết hạn', 'Đã hủy']

export const CLAIM_STATUS_OPTIONS = [
  { value: 0, label: 'Tiếp nhận FNOL' },
  { value: 4, label: 'Giám định hiện trường' },
  { value: 5, label: 'Báo giá Gara' },
  { value: 1, label: 'Đã duyệt BT' },
  { value: 3, label: 'Đã chi trả' },
  { value: 2, label: 'Từ chối' }
]
