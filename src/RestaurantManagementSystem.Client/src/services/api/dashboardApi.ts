
import apiClient from './apiClient'

import {
    DashboardPeriod,
    type DashboardSummaryDto,
    type DashboardBreakdownDto,
    type DashboardOrderStatisticsDto,
    type DashboardOrderTypeBreakdownDto,
    type DashboardSalesTrendDto,
    type DashboardTopProductsDto,
} from '../../features/dashboard/types/dashboard.types'

interface DashboardRequestParams {
    period: DashboardPeriod
}

interface TopProductsRequestParams extends DashboardRequestParams {
    limit?: number
}

const dashboardApi = {
    getSummary: async (
        params: DashboardRequestParams,
    ): Promise<DashboardSummaryDto> => {
        const response = await apiClient.get<DashboardSummaryDto>(
            '/dashboard/summary',
            { params },
        )

        return response.data
    },

    getBreakdown: async (
        params: DashboardRequestParams,
    ): Promise<DashboardBreakdownDto> => {
        const response = await apiClient.get<DashboardBreakdownDto>(
            '/dashboard/breakdown',
            { params },
        )

        return response.data
    },

    getSalesTrend: async (
        params: DashboardRequestParams,
    ): Promise<DashboardSalesTrendDto> => {
        const response = await apiClient.get<DashboardSalesTrendDto>(
            '/dashboard/sales-trend',
            { params },
        )

        return response.data
    },

    getTopProducts: async (
        params: TopProductsRequestParams,
    ): Promise<DashboardTopProductsDto> => {
        const response = await apiClient.get<DashboardTopProductsDto>(
            '/dashboard/top-products',
            { params },
        )

        return response.data
    },

    getOrderStatistics: async (
        params: DashboardRequestParams,
    ): Promise<DashboardOrderStatisticsDto> => {
        const response = await apiClient.get<DashboardOrderStatisticsDto>(
            '/dashboard/order-statistics',
            { params },
        )

        return response.data
    },

    getOrderTypeBreakdown: async (
        params: DashboardRequestParams,
    ): Promise<DashboardOrderTypeBreakdownDto> => {
        const response = await apiClient.get<DashboardOrderTypeBreakdownDto>(
            '/dashboard/order-type-breakdown',
            { params },
        )

        return response.data
    },
}

export default dashboardApi
