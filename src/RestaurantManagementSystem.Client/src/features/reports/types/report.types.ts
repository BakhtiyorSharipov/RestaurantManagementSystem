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
    /** Walk-in sales apart from sales to regular customers. */
    customers: CustomerSalesDto | null
}

export interface CustomerSalesDto {
    walkInOrdersCount: number
    walkInRevenue: number
    customerOrdersCount: number
    customerRevenue: number
    /** The part of customer revenue bought on account (pay later). */
    onAccountRevenue: number
    byCustomer: {
        customerId: string
        customerName: string
        ordersCount: number
        revenue: number
        onAccount: number
    }[]
    /** What customers paid towards their accounts in the period. */
    paymentsReceived: number
    paymentsReceivedByMethod: SalesByPaymentDto[]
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