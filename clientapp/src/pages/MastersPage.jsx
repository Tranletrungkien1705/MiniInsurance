import React, { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Pagination } from '../components/Pagination'
import { Badge, ConfirmModal, ExportToolbar, Modal } from '../components/UiShared'

const MASTER_SPECS = {
  customers: {
    title: 'Danh mục Khách hàng / Chủ xe (KYC & NĐ 13/2023)',
    subtitle: 'Chuẩn hóa thông tin định danh CCCD/MST & hạng khách hàng VIP/Fleet',
    searchable: true,
    columns: [
      { key: 'customerCode', label: 'Mã KH', mono: true },
      { key: 'fullName', label: 'Họ tên / Doanh nghiệp', bold: true },
      { key: 'customerType', label: 'Phân loại' },
      { key: 'identityOrTaxNo', label: 'CCCD / MST', mono: true },
      { key: 'phone', label: 'SĐT', mono: true },
      { key: 'provinceCity', label: 'Tỉnh/TP' },
      { key: 'customerTier', label: 'Hạng KH' },
      { key: 'kycStatus', label: 'KYC', badge: v => (v === 'Verified' ? 'success' : 'warning') }
    ],
    defaults: { customerCode: '', customerType: 'Individual', fullName: '', identityOrTaxNo: '', phone: '', email: '', address: '', provinceCity: 'Hà Nội', kycStatus: 'Verified', customerTier: 'Standard', isActive: true },
    fields: [
      { key: 'customerCode', label: 'Mã KH', placeholder: 'KH-0017' },
      { key: 'fullName', label: 'Họ tên / Doanh nghiệp *', required: true },
      { key: 'customerType', label: 'Loại khách hàng', type: 'select', options: [['Individual', 'Cá nhân'], ['Corporate', 'Doanh nghiệp / Fleet']] },
      { key: 'identityOrTaxNo', label: 'CCCD / Mã số thuế', required: true },
      { key: 'phone', label: 'Số điện thoại' },
      { key: 'email', label: 'Email' },
      { key: 'provinceCity', label: 'Tỉnh / Thành phố' },
      { key: 'customerTier', label: 'Hạng khách hàng', type: 'select', options: [['Standard', 'Standard'], ['VIP', 'VIP'], ['FleetCorporate', 'Fleet Corporate']] },
      { key: 'kycStatus', label: 'Trạng thái KYC', type: 'select', options: [['Verified', 'Đã xác thực KYC'], ['Unverified', 'Chờ xác thực']] },
      { key: 'address', label: 'Địa chỉ', span: true }
    ]
  },
  vehicles: {
    title: 'Hồ sơ Phương tiện & Số khung VIN',
    subtitle: 'Tra cứu chuẩn hóa biển số, số khung VIN, xe điện EV & cấp NCB',
    searchable: true,
    columns: [
      { key: 'plateNumber', label: 'Biển số', mono: true, bold: true },
      { key: 'vinNumber', label: 'Số khung VIN', mono: true },
      { key: 'model', label: 'Dòng xe' },
      { key: 'manufactureYear', label: 'Năm SX', align: 'right' },
      { key: 'vehicleCategory', label: 'Nhóm xe' },
      { key: 'estimatedMarketValue', label: 'Giá trị ước tính', align: 'right', money: true },
      { key: 'currentNcbLevel', label: 'NCB', align: 'right' },
      { key: 'isElectricVehicle', label: 'EV', boolLabel: ['Xe điện EV', 'Xe xăng/dầu'] }
    ],
    defaults: { plateNumber: '', vinNumber: '', engineNumber: '', brand: 'Hyundai', model: '', manufactureYear: new Date().getFullYear(), vehicleCategory: 'SedanUnder6', usageType: 'NonCommercial', seatCount: 5, estimatedMarketValue: 750000000, currentNcbLevel: 0, isElectricVehicle: false, isBlacklisted: false, isActive: true },
    fields: [
      { key: 'plateNumber', label: 'Biển số xe *', required: true },
      { key: 'vinNumber', label: 'Số khung VIN (17 ký tự)' },
      { key: 'brand', label: 'Hãng xe' },
      { key: 'model', label: 'Dòng xe / Phiên bản' },
      { key: 'manufactureYear', label: 'Năm SX', type: 'number' },
      { key: 'vehicleCategory', label: 'Nhóm xe', type: 'select', options: [['SedanUnder6', 'Sedan / CUV <= 6 chỗ'], ['SuvMpv6To11', 'SUV / MPV 7-11 chỗ'], ['ElectricVehicle', 'Xe điện EV'], ['Pickup', 'Pickup / Bán tải']] },
      { key: 'usageType', label: 'Mục đích sử dụng', type: 'select', options: [['NonCommercial', 'Gia đình'], ['RideHailingTaxi', 'KDVT / Taxi'], ['CommercialCargo', 'Chở hàng']] },
      { key: 'seatCount', label: 'Số chỗ ngồi', type: 'number' },
      { key: 'estimatedMarketValue', label: 'Giá trị thị trường (₫)', type: 'number' },
      { key: 'currentNcbLevel', label: 'Cấp NCB (-2..+3)', type: 'number' },
      { key: 'isElectricVehicle', label: 'Xe điện EV (IONIQ 5 / Pin cao áp)', type: 'checkbox' },
      { key: 'isBlacklisted', label: 'Cảnh báo Blacklist giám định', type: 'checkbox' }
    ]
  },
  tariffs: {
    title: 'Sản phẩm & Ma trận Biểu phí Bảo hiểm',
    subtitle: 'Biểu phí TNDS NĐ 67/2023/NĐ-CP & Vật chất xe theo Hãng BH / Nhóm xe / Độ tuổi',
    searchable: true,
    columns: [
      { key: 'productCode', label: 'Mã SP', mono: true, bold: true },
      { key: 'productName', label: 'Tên gói sản phẩm' },
      { key: 'vehicleCategory', label: 'Nhóm xe' },
      { key: 'usageType', label: 'Mục đích' },
      { key: 'fixedNetPremium', label: 'Phí cố định NĐ67', align: 'right', money: true },
      { key: 'baseRatePct', label: 'Tỷ lệ %', align: 'right' },
      { key: 'minPremium', label: 'Phí tối thiểu', align: 'right', money: true },
      { key: 'isActive', label: 'Trạng thái', boolBadge: ['Hoạt động', 'Ngưng'] }
    ],
    defaults: { insurerId: 1, productCode: '', productName: '', insuranceType: 1, vehicleCategory: 'SedanUnder6', usageType: 'NonCommercial', minVehicleAge: 0, maxVehicleAge: 10, fixedNetPremium: 0, baseRatePct: 1.45, minPremium: 4500000, vatRatePct: 10, motorFundPct: 1, isActive: true },
    fields: [
      { key: 'productCode', label: 'Mã sản phẩm *' },
      { key: 'productName', label: 'Tên gói sản phẩm *', required: true },
      { key: 'insurerId', label: 'ID Hãng BH', type: 'number' },
      { key: 'insuranceType', label: 'Nghiệp vụ', type: 'select', num: true, options: [[0, 'TNDS bắt buộc'], [1, 'Vật chất thân vỏ'], [2, 'Tai nạn người ngồi']] },
      { key: 'vehicleCategory', label: 'Nhóm xe', type: 'select', options: [['SedanUnder6', 'Sedan <= 6 chỗ'], ['SuvMpv6To11', 'SUV/MPV 7-11 chỗ'], ['ElectricVehicle', 'Xe điện EV']] },
      { key: 'usageType', label: 'Mục đích', type: 'select', options: [['NonCommercial', 'Gia đình'], ['RideHailingTaxi', 'KDVT/Taxi']] },
      { key: 'fixedNetPremium', label: 'Phí cố định NĐ67 (₫)', type: 'number' },
      { key: 'baseRatePct', label: 'Tỷ lệ phí Vật chất (%)', type: 'number' },
      { key: 'minPremium', label: 'Phí tối thiểu (₫)', type: 'number' },
      { key: 'isActive', label: 'Đang áp dụng', type: 'checkbox' }
    ]
  },
  riders: {
    title: 'Điều khoản Bổ sung (ĐKBS) & Mức Khấu trừ',
    subtitle: 'Thủy kích, Sửa chữa chính hãng MiniService, Mất cắp bộ phận, Không khấu hao',
    searchable: true,
    columns: [
      { key: 'code', label: 'Mã ĐKBS', mono: true, bold: true },
      { key: 'name', label: 'Tên điều khoản bổ sung' },
      { key: 'pricingMode', label: 'Cách tính phí' },
      { key: 'rateOrAmount', label: 'Tỷ lệ / Số tiền', align: 'right' },
      { key: 'minFee', label: 'Phí tối thiểu', align: 'right', money: true },
      { key: 'deductibleLevel', label: 'Khấu trừ chuẩn', align: 'right', money: true },
      { key: 'coverageSummary', label: 'Phạm vi bảo hiểm' },
      { key: 'isActive', label: 'Trạng thái', boolBadge: ['Hoạt động', 'Ngưng'] }
    ],
    defaults: { code: '', name: '', applicableType: 1, pricingMode: 'PercentOfSumInsured', rateOrAmount: 0.1, minFee: 500000, deductibleLevel: 500000, coverageSummary: '', isActive: true },
    fields: [
      { key: 'code', label: 'Mã ĐKBS' },
      { key: 'name', label: 'Tên điều khoản bổ sung *', required: true },
      { key: 'pricingMode', label: 'Cách tính', type: 'select', options: [['PercentOfSumInsured', '% Giá trị xe'], ['FixedAmount', 'Số tiền cố định']] },
      { key: 'rateOrAmount', label: 'Tỷ lệ (%) hoặc Số tiền', type: 'number' },
      { key: 'minFee', label: 'Phí tối thiểu (₫)', type: 'number' },
      { key: 'deductibleLevel', label: 'Mức khấu trừ (₫)', type: 'number' },
      { key: 'coverageSummary', label: 'Tóm tắt phạm vi điều khoản', span: true },
      { key: 'isActive', label: 'Đang áp dụng', type: 'checkbox' }
    ]
  },
  agents: {
    title: 'Tư vấn viên, Đại lý con & Chứng chỉ BTC (TT67/2023)',
    subtitle: 'Kiểm soát hiệu lực Chứng chỉ Đại lý bảo hiểm trước khi cấp đơn & chia hoa hồng',
    searchable: true,
    columns: [
      { key: 'agentCode', label: 'Mã TVV', mono: true, bold: true },
      { key: 'fullName', label: 'Họ tên / Đại lý', bold: true },
      { key: 'phone', label: 'SĐT', mono: true },
      { key: 'channelType', label: 'Kênh phân phối' },
      { key: 'agentLicenseNo', label: 'Số chứng chỉ BTC', mono: true },
      { key: 'licenseExpiryDate', label: 'Hết hạn CCĐL', date: true },
      { key: 'bankName', label: 'Ngân hàng nhận HH' },
      { key: 'isActive', label: 'Trạng thái', boolBadge: ['Hoạt động', 'Khóa'] }
    ],
    defaults: { agentCode: '', fullName: '', phone: '', email: '', channelType: 'ShowroomStaff', agentLicenseNo: '', licenseExpiryDate: new Date(Date.now() + 365 * 86400000).toISOString().slice(0, 10), taxCode: '', bankAccountNo: '', bankName: 'Techcombank', isActive: true },
    fields: [
      { key: 'agentCode', label: 'Mã TVV' },
      { key: 'fullName', label: 'Họ tên / Đại lý *', required: true },
      { key: 'phone', label: 'Số điện thoại' },
      { key: 'email', label: 'Email' },
      { key: 'channelType', label: 'Kênh bán', type: 'select', options: [['ShowroomStaff', 'Showroom Staff'], ['InternalSales', 'Internal Sales'], ['CollaboratorCTV', 'Cộng tác viên'], ['SubAgency', 'Đại lý Ủy quyền']] },
      { key: 'agentLicenseNo', label: 'Số chứng chỉ BTC *' },
      { key: 'licenseExpiryDate', label: 'Ngày hết hạn CCĐL', type: 'date' },
      { key: 'bankAccountNo', label: 'STK Ngân hàng' },
      { key: 'bankName', label: 'Tên Ngân hàng' },
      { key: 'isActive', label: 'Đang hoạt động', type: 'checkbox' }
    ]
  },
  garages: {
    title: 'Xưởng Sửa chữa & Gara Bảo lãnh (Liên kết MiniService)',
    subtitle: 'Quản lý mạng lưới xưởng chính hãng, bảo lãnh thanh toán trực tiếp & TAT sửa chữa',
    searchable: true,
    columns: [
      { key: 'garageCode', label: 'Mã Gara', mono: true, bold: true },
      { key: 'name', label: 'Tên xưởng sửa chữa', bold: true },
      { key: 'garageTier', label: 'Phân hạng' },
      { key: 'provinceCity', label: 'Tỉnh/TP' },
      { key: 'hotline', label: 'Hotline', mono: true },
      { key: 'standardLaborRate', label: 'Đơn giá nhân công', align: 'right', money: true },
      { key: 'avgRepairTatDays', label: 'TAT TB (ngày)', align: 'right' },
      { key: 'hasDirectGuarantee', label: 'Bảo lãnh TT', boolLabel: ['Có bảo lãnh', 'Không'] }
    ],
    defaults: { garageCode: '', name: '', garageTier: 'AuthorizedOEM', provinceCity: 'Hà Nội', address: '', hotline: '', serviceAdvisorName: '', bankAccountNo: '', bankName: '', isLinkedMiniService: true, hasDirectGuarantee: true, standardLaborRate: 360000, partsDiscountPct: 5, avgRepairTatDays: 3, isActive: true },
    fields: [
      { key: 'garageCode', label: 'Mã Gara' },
      { key: 'name', label: 'Tên Xưởng / Gara *', required: true },
      { key: 'garageTier', label: 'Phân hạng', type: 'select', options: [['AuthorizedOEM', 'Xưởng chính hãng OEM'], ['PartnerStandard', 'Gara đối tác'], ['External', 'Gara ngoài']] },
      { key: 'provinceCity', label: 'Tỉnh / Thành phố' },
      { key: 'address', label: 'Địa chỉ' },
      { key: 'hotline', label: 'Hotline' },
      { key: 'serviceAdvisorName', label: 'Cố vấn dịch vụ' },
      { key: 'standardLaborRate', label: 'Đơn giá công (₫/giờ)', type: 'number' },
      { key: 'avgRepairTatDays', label: 'TAT sửa chữa TB (ngày)', type: 'number' },
      { key: 'isLinkedMiniService', label: 'Liên kết API MiniService', type: 'checkbox' },
      { key: 'hasDirectGuarantee', label: 'Có Bảo lãnh thanh toán trực tiếp', type: 'checkbox' }
    ]
  },
  banks: {
    title: 'Ngân hàng & Tổ chức Tín dụng Thụ hưởng (Lienholder)',
    subtitle: 'Điều khoản thụ hưởng tự động trên GCN BH & Khóa giải chấp khi chi trả bồi thường',
    searchable: true,
    columns: [
      { key: 'bankCode', label: 'Mã NH', mono: true, bold: true },
      { key: 'bankName', label: 'Tên Ngân hàng', bold: true },
      { key: 'branchName', label: 'Chi nhánh' },
      { key: 'hotline', label: 'Hotline', mono: true },
      { key: 'requireReleaseOverAmount', label: 'Ngưỡng giải chấp', align: 'right', money: true },
      { key: 'standardLienClause', label: 'Điều khoản thụ hưởng trên GCN' },
      { key: 'isActive', label: 'Trạng thái', boolBadge: ['Hoạt động', 'Ngưng'] }
    ],
    defaults: { bankCode: '', bankName: '', branchName: '', lienContactName: '', lienContactEmail: '', hotline: '', standardLienClause: 'Quyền lợi bồi thường ưu tiên chi trả cho Ngân hàng thụ hưởng theo HĐTD.', requireReleaseOverAmount: 10000000, isActive: true },
    fields: [
      { key: 'bankCode', label: 'Mã Ngân hàng *', required: true },
      { key: 'bankName', label: 'Tên Ngân hàng *', required: true },
      { key: 'branchName', label: 'Chi nhánh' },
      { key: 'hotline', label: 'Hotline' },
      { key: 'lienContactName', label: 'Đầu mối giải chấp' },
      { key: 'requireReleaseOverAmount', label: 'Ngưỡng giải chấp (₫)', type: 'number' },
      { key: 'standardLienClause', label: 'Điều khoản thụ hưởng trên GCN PDF', span: true },
      { key: 'isActive', label: 'Đang hoạt động', type: 'checkbox' }
    ]
  },
  'commission-schemes': {
    title: 'Cấu hình Biểu Hoa hồng Đại lý (Trần luật TT67/2023/TT-BTC)',
    subtitle: 'Ngăn chặn cấu hình vượt trần pháp luật <= 20% & nguồn hạch toán CommissionLedger',
    searchable: false,
    columns: [
      { key: 'insurerName', label: 'Hãng Bảo hiểm', bold: true },
      { key: 'typeText', label: 'Nghiệp vụ' },
      { key: 'channelType', label: 'Kênh bán' },
      { key: 'insurerCommissionPct', label: 'HH Hãng (%)', align: 'right' },
      { key: 'legalCapPct', label: 'Trần TT67 (%)', align: 'right' },
      { key: 'agentSharePct', label: 'Chia TVV (%)', align: 'right' },
      { key: 'clawbackWindowDays', label: 'Clawback (Ngày)', align: 'right' },
      { key: 'isActive', label: 'Trạng thái', boolBadge: ['Áp dụng', 'Ngưng'] }
    ],
    defaults: { insurerId: 1, insuranceType: 1, channelType: 'ShowroomStaff', insurerCommissionPct: 15, legalCapPct: 20, agentSharePct: 40, managerOverridePct: 5, clawbackWindowDays: 365, isActive: true },
    fields: [
      { key: 'insurerId', label: 'ID Hãng BH *', type: 'number', required: true },
      { key: 'insuranceType', label: 'Nghiệp vụ', type: 'select', num: true, options: [[0, 'TNDS bắt buộc'], [1, 'Vật chất thân vỏ'], [2, 'Tai nạn người ngồi']] },
      { key: 'channelType', label: 'Kênh phân phối', type: 'select', options: [['ShowroomStaff', 'Showroom Staff'], ['InternalSales', 'Internal Sales'], ['CollaboratorCTV', 'CTV'], ['SubAgency', 'Đại lý con']] },
      { key: 'insurerCommissionPct', label: 'Hoa hồng từ Hãng (% <= 20%)', type: 'number', required: true },
      { key: 'legalCapPct', label: 'Trần luật TT67 (%)', type: 'number' },
      { key: 'agentSharePct', label: '% Chi lại TVV', type: 'number' },
      { key: 'clawbackWindowDays', label: 'Cửa sổ Clawback (ngày)', type: 'number' },
      { key: 'isActive', label: 'Đang áp dụng', type: 'checkbox' }
    ]
  }
}

export function MastersPage({ notify, resourceProp }) {
  const params = useParams()
  const resource = resourceProp || params.resource || 'customers'
  const spec = MASTER_SPECS[resource]

  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15, totalPages: 1 })
  const [modalTarget, setModalTarget] = useState(null)
  const [confirmDelete, setConfirmDelete] = useState(null)
  const [auditTab, setAuditTab] = useState('audit-logs')

  const isAudit = resource === 'audit'

  const load = (p = page, ps = pageSize) => {
    const ep = isAudit ? auditTab : resource
    api.masterList(ep, { q, page: p, pageSize: ps })
      .then(r => setPaged(r.data))
      .catch(e => notify(false, e.message))
  }

  useEffect(() => {
    setPage(1)
    setQ('')
    setModalTarget(null)
    load(1, pageSize)
  }, [resource, auditTab])

  useEffect(() => { load(page, pageSize) }, [page, pageSize])

  const saveForm = async () => {
    try {
      const payload = { ...modalTarget }
      spec.fields.forEach(fld => {
        if (fld.type === 'number' || fld.num) payload[fld.key] = Number(payload[fld.key] ?? 0)
        if (fld.type === 'date' && !payload[fld.key]) payload[fld.key] = null
      })
      if (modalTarget.id) {
        const r = await api.masterUpdate(resource, modalTarget.id, payload)
        notify(true, r.data.msg || 'Đã cập nhật bản ghi.')
      } else {
        await api.masterCreate(resource, payload)
        notify(true, 'Đã thêm mới bản ghi.')
      }
      setModalTarget(null)
      load(1, pageSize)
    } catch (e) {
      notify(false, e.message)
    }
  }

  const doDelete = async () => {
    try {
      const r = await api.masterDelete(resource, confirmDelete.id)
      setConfirmDelete(null)
      notify(true, r.data.msg || 'Đã xóa.')
      load(page, pageSize)
    } catch (e) {
      setConfirmDelete(null)
      notify(false, e.message)
    }
  }

  if (isAudit) {
    return (
      <>
        <div className="filter-bar">
          <div className="row" style={{ flex: 1 }}>
            <button type="button" className={`btn sm ${auditTab === 'audit-logs' ? '' : 'ghost'}`} onClick={() => setAuditTab('audit-logs')}>Nhật ký Kiểm toán (AuditLogs)</button>
            <button type="button" className={`btn sm ${auditTab === 'outbox' ? '' : 'ghost'}`} onClick={() => setAuditTab('outbox')}>Hàng đợi Tích hợp (IntegrationOutbox)</button>
          </div>
        </div>
        <ExportToolbar
          title={auditTab === 'audit-logs' ? 'Nhật ký Kiểm toán Nghiệp vụ Bất biến (AuditLogs)' : 'Hàng đợi Tích hợp Liên ứng dụng (Showroom / MiniService / TT78)'}
          onNotify={notify}
          onExcel={() => api.exportCurrentTable(
            'xlsx',
            auditTab === 'audit-logs' ? 'Nhật ký Kiểm toán Nghiệp vụ MiniInsurance' : 'Hàng đợi Tích hợp Outbox MiniInsurance',
            auditTab === 'audit-logs'
              ? ['Thời gian', 'Đối tượng', 'Mã / ID', 'Hành động', 'Người thực hiện', 'Chi tiết']
              : ['Thời gian', 'Ứng dụng đích', 'Sự kiện', 'Idempotency Key', 'Trạng thái', 'Kết quả'],
            (paged.items || []).map(row => auditTab === 'audit-logs'
              ? [fmtDate(row.createdAt), row.entityName, row.entityId, row.action, `${row.actorName} (${row.actorRole})`, row.summary]
              : [fmtDate(row.createdAt), row.targetApp, row.eventType, row.idempotencyKey, row.status, row.responseJson || row.payloadJson || '']),
            auditTab === 'audit-logs' ? 'AuditLogs' : 'IntegrationOutbox'
          )}
          onPdf={() => api.exportCurrentTable(
            'pdf',
            auditTab === 'audit-logs' ? 'NHẬT KÝ KIỂM TOÁN NGHIỆP VỤ (AUDIT LOGS)' : 'HÀNG ĐỢI TÍCH HỢP LIÊN ỨNG DỤNG (OUTBOX)',
            auditTab === 'audit-logs'
              ? ['Thời gian', 'Đối tượng', 'Mã / ID', 'Hành động', 'Người thực hiện', 'Chi tiết']
              : ['Thời gian', 'Ứng dụng đích', 'Sự kiện', 'Idempotency Key', 'Trạng thái'],
            (paged.items || []).map(row => auditTab === 'audit-logs'
              ? [fmtDate(row.createdAt), row.entityName, String(row.entityId), row.action, `${row.actorName} (${row.actorRole})`, row.summary]
              : [fmtDate(row.createdAt), row.targetApp, row.eventType, row.idempotencyKey, row.status])
          )}
        />
        <div className="card" style={{ padding: 0 }}>
          <div className="table-wrap">
            <table>
              <thead>
                {auditTab === 'audit-logs'
                  ? <tr><th>Thời gian</th><th>Đối tượng</th><th>Mã / ID</th><th>Hành động</th><th>Người thực hiện</th><th>Chi tiết</th></tr>
                  : <tr><th>Thời gian</th><th>Ứng dụng đích</th><th>Sự kiện</th><th>Idempotency Key</th><th>Trạng thái</th><th>Kết quả</th></tr>}
              </thead>
              <tbody>
                {paged.items.map(row => (
                  auditTab === 'audit-logs' ? (
                    <tr key={row.id}>
                      <td>{fmtDate(row.createdAt)}</td>
                      <td className="mono">{row.entityName}</td>
                      <td className="mono"><b>{row.entityId}</b></td>
                      <td><Badge text={row.action} css="primary" /></td>
                      <td>{row.actorName} ({row.actorRole})</td>
                      <td>{row.summary}</td>
                    </tr>
                  ) : (
                    <tr key={row.id}>
                      <td>{fmtDate(row.createdAt)}</td>
                      <td><b>{row.targetApp}</b></td>
                      <td>{row.eventType}</td>
                      <td className="mono">{row.idempotencyKey}</td>
                      <td><Badge text={row.status} css={row.status === 'Processed' ? 'success' : 'warning'} /></td>
                      <td className="mono muted" style={{ maxWidth: 280, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{row.responseJson || row.payloadJson}</td>
                    </tr>
                  )
                ))}
                {paged.items.length === 0 && <tr><td colSpan={6} className="muted">Chưa có bản ghi.</td></tr>}
              </tbody>
            </table>
          </div>
          <Pagination page={paged.page} pageSize={paged.pageSize} total={paged.total} totalPages={paged.totalPages} onPageChange={setPage} onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
        </div>
      </>
    )
  }

  if (!spec) return <div className="card"><span className="muted">Không tìm thấy danh mục Master: {resource}</span></div>

  return (
    <>
      <ExportToolbar
        title={spec.title}
        subtitle={spec.subtitle}
        onNotify={notify}
        onExcel={() => api.exportMasterXlsx(resource)}
        onPdf={() => api.exportMasterPdf(resource)}
      >
        {spec.searchable && (
          <>
            <input style={{ width: 220 }} value={q} onChange={e => setQ(e.target.value)} onKeyDown={e => e.key === 'Enter' && load(1, pageSize)} placeholder="Tìm kiếm nhanh..." />
            <button type="button" className="btn ghost sm" onClick={() => load(1, pageSize)}>Tìm</button>
          </>
        )}
        <button type="button" className="btn sm" onClick={() => setModalTarget({ ...spec.defaults })}>+ Thêm mới</button>
      </ExportToolbar>

      <div className="card" style={{ padding: 0 }}>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                {spec.columns.map(c => <th key={c.key} className={c.align === 'right' ? 'right' : ''}>{c.label}</th>)}
                <th>Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {paged.items.map(row => (
                <tr key={row.id}>
                  {spec.columns.map(c => {
                    const v = row[c.key]
                    if (c.boolBadge) return <td key={c.key}><Badge text={v ? c.boolBadge[0] : c.boolBadge[1]} css={v ? 'success' : 'secondary'} /></td>
                    if (c.boolLabel) return <td key={c.key}><Badge text={v ? c.boolLabel[0] : c.boolLabel[1]} css={v ? 'primary' : 'secondary'} /></td>
                    if (c.badge) return <td key={c.key}><Badge text={v || '—'} css={c.badge(v)} /></td>
                    if (c.money) return <td key={c.key} className="right tnum">{fmtMoney(v)}</td>
                    if (c.date) return <td key={c.key}>{fmtDate(v)}</td>
                    return <td key={c.key} className={`${c.mono ? 'mono ' : ''}${c.align === 'right' ? 'right tnum' : ''}`}>{c.bold ? <b>{v ?? '—'}</b> : (v ?? '—')}</td>
                  })}
                  <td>
                    <div className="row" style={{ gap: 4 }}>
                      <button type="button" className="btn ghost xs" onClick={() => setModalTarget({ ...row })}>Sửa</button>
                      <button type="button" className="btn danger xs" onClick={() => setConfirmDelete(row)}>Xóa</button>
                    </div>
                  </td>
                </tr>
              ))}
              {paged.items.length === 0 && <tr><td colSpan={spec.columns.length + 1} className="muted">Chưa có dữ liệu.</td></tr>}
            </tbody>
          </table>
        </div>
        <Pagination page={paged.page} pageSize={paged.pageSize} total={paged.total} totalPages={paged.totalPages} onPageChange={setPage} onPageSizeChange={ps => { setPageSize(ps); setPage(1) }} />
      </div>

      {modalTarget && (
        <Modal title={`${modalTarget.id ? 'Chỉnh sửa' : 'Thêm mới'} — ${spec.title}`} onClose={() => setModalTarget(null)}
          foot={<><button type="button" className="btn gray sm" onClick={() => setModalTarget(null)}>Hủy</button><button type="button" className="btn sm" onClick={saveForm}>Lưu dữ liệu</button></>}>
          <div className="form-grid">
            {spec.fields.map(fld => (
              <div key={fld.key} style={fld.span ? { gridColumn: '1 / -1' } : undefined}>
                {fld.type === 'checkbox' ? (
                  <label className="row" style={{ marginTop: 18, cursor: 'pointer' }}>
                    <input type="checkbox" checked={Boolean(modalTarget[fld.key])} onChange={e => setModalTarget({ ...modalTarget, [fld.key]: e.target.checked })} />
                    <span>{fld.label}</span>
                  </label>
                ) : fld.type === 'select' ? (
                  <>
                    <label>{fld.label}</label>
                    <select value={modalTarget[fld.key] ?? ''} onChange={e => setModalTarget({ ...modalTarget, [fld.key]: e.target.value })}>
                      {fld.options.map(([val, lbl]) => <option key={val} value={val}>{lbl}</option>)}
                    </select>
                  </>
                ) : (
                  <>
                    <label>{fld.label}</label>
                    <input
                      type={fld.type || 'text'}
                      value={fld.type === 'date' && modalTarget[fld.key] ? String(modalTarget[fld.key]).slice(0, 10) : (modalTarget[fld.key] ?? '')}
                      placeholder={fld.placeholder}
                      onChange={e => setModalTarget({ ...modalTarget, [fld.key]: e.target.value })}
                    />
                  </>
                )}
              </div>
            ))}
          </div>
        </Modal>
      )}

      {confirmDelete && (
        <ConfirmModal
          title="Xác nhận xóa bản ghi Master Data"
          message="Bạn có chắc chắn muốn xóa bản ghi này khỏi cơ sở dữ liệu?"
          onConfirm={doDelete}
          onCancel={() => setConfirmDelete(null)}
        />
      )}
    </>
  )
}
