
export const DashboardPeriod = {
    Daily: 0,
    Weekly: 1,
    Monthly: 2,
} as const

export type DashboardPeriod =
    (typeof DashboardPeriod)[keyof typeof DashboardPeriod]

export interface DashboardSummaryDto {
    periodStart: string
    periodEnd: string
    totalRevenue: number
    costOfGoodsSold: number
    totalExpenses: number
    netProfit: number
    completedOrdersCount: number
    cancelledOrdersCount: number
}

export interface DashboardBreakdownDto {
    periodStart: string
    periodEnd: string
    revenueByCategory: RevenueCategoryDto[]
    expensesByCategory: ExpenseCategoryBreakdownDto[]
}

export interface RevenueCategoryDto {
    categoryId: string
    categoryName: string
    revenue: number
}

export interface ExpenseCategoryBreakdownDto {
    categoryId: string
    categoryName: string
    totalAmount: number
}

export interface DashboardOrderStatisticsDto {
    periodStart: string
    periodEnd: string
    totalOrders: number
    completedOrders: number
    cancelledOrders: number
    averageOrderValue: number
    completionRate: number
}

export interface DashboardOrderTypeBreakdownDto {
    periodStart: string
    periodEnd: string
    totalOrders: number
    items: OrderTypeBreakdownDto[]
}

export interface OrderTypeBreakdownDto {
    orderType: number
    ordersCount: number
    revenue: number
    percentage: number
}

export interface DashboardSalesTrendDto {
    periodStart: string
    periodEnd: string
    items: SalesTrendItemDto[]
}

export interface SalesTrendItemDto {
    periodStart: string
    revenue: number
    ordersCount: number
}

export interface DashboardTopProductsDto {
    periodStart: string
    periodEnd: string
    products: TopSellingProductDto[]
}

export interface TopSellingProductDto {
    productId: string
    productName: string
    quantitySold: number
    unit: number
    totalRevenue: number
}
