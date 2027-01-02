export interface ReportDateRangeRequest {
    fromDate: string
    toDate: string
}

export interface SalesReportDto {
    fromUtc: string
    toUtc: string
    totalRevenue: number
    completedOrdersCount: number
    cancelledOrdersCount: number
    averageOrderValue: number
    byPayment: SalesByPaymentDto[] | null
}

export interface SalesByPaymentDto {
    method: number | null
    provider: string | null
    ordersCount: number
    amount: number
}

export interface TopProductsReportDto {
    fromUtc: string
    toUtc: string
    products: ReportTopSellingProductDto[]
    /** Products sold inside combos (the combo itself is in products, with its revenue). */
    inCombos?: ReportComboContentDto[] | null
}

export interface ReportComboContentDto {
    productId: string
    productName: string
    quantitySold: number
    unit: number
}

export interface ReportTopSellingProductDto {
    productId: string
    productName: string
    quantitySold: number
    unit: number
    totalRevenue: number
}

export interface ExpensesReportDto {
    fromUtc: string
    toUtc: string
    totalExpenses: number
    categories: ExpenseReportCategoryDto[]
}

export interface ExpenseReportCategoryDto {
    categoryId: string
    categoryName: string
    totalAmount: number
    expensesCount: number
}

export interface ProfitLossReportDto {
    fromUtc: string
    toUtc: string
    revenue: number
    costOfGoodsSold: number
    grossProfit: number
    totalExpenses: number
    netProfit: number
}