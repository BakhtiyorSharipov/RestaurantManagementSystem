import apiClient from './apiClient'

import type {
    ReportDateRangeRequest,
    SalesReportDto,
    TopProductsReportDto,
    ExpensesReportDto,
    ProfitLossReportDto,
} from '../../features/reports/types/report.types'

interface TopProductsRequestParams extends ReportDateRangeRequest {
    limit?: number
}

const reportApi = {
    getSales: async (
        params: ReportDateRangeRequest,
    ): Promise<SalesReportDto> => {
        const response = await apiClient.get<SalesReportDto>(
            '/reports/sales',
            { params },
        )

        return response.data
    },

    getTopProducts: async (
        params: TopProductsRequestParams,
    ): Promise<TopProductsReportDto> => {
        const response = await apiClient.get<TopProductsReportDto>(
            '/reports/top-products',
            { params },
        )

        return response.data
    },

    getExpenses: async (
        params: ReportDateRangeRequest,
    ): Promise<ExpensesReportDto> => {
        const response = await apiClient.get<ExpensesReportDto>(
            '/reports/expenses',
            { params },
        )

        return response.data
    },

    getProfitLoss: async (
        params: ReportDateRangeRequest,
    ): Promise<ProfitLossReportDto> => {
        const response = await apiClient.get<ProfitLossReportDto>(
            '/reports/profit-loss',
            { params },
        )

        return response.data
    },
}

export default reportApi