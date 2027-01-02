import apiClient from './apiClient'

import type {
    CustomerDto,
    CustomerListDto,
    CustomerPaymentDto,
    CustomerStatementDto,
    RegularOrderDto,
    SaveCustomerRequest,
    SaveRegularOrderRequest,
    TodayRegularOrderDto,
} from '../../features/customers/types/customer.types'
import type { PaginationResponse } from '../../types/pagination.types'

const customerApi = {
    getCustomers: async (params: {
        page?: number
        pageSize?: number
        search?: string
        isActive?: boolean
    } = {}): Promise<PaginationResponse<CustomerListDto>> => {
        const response = await apiClient.get('/customers', {
            params: { page: 1, pageSize: 50, ...params },
        })
        return response.data
    },

    getCustomer: async (id: string): Promise<CustomerDto> => {
        const response = await apiClient.get(`/customers/${id}`)
        return response.data
    },

    createCustomer: async (request: SaveCustomerRequest): Promise<CustomerListDto> => {
        const response = await apiClient.post('/customers', request)
        return response.data
    },

    updateCustomer: async (id: string, request: SaveCustomerRequest): Promise<CustomerListDto> => {
        const response = await apiClient.put(`/customers/${id}`, request)
        return response.data
    },

    setActive: async (id: string, isActive: boolean): Promise<void> => {
        await apiClient.put(`/customers/${id}/${isActive ? 'reactivate' : 'deactivate'}`)
    },

    updatePrices: async (id: string, prices: { productId: string; price: number }[]): Promise<void> => {
        await apiClient.put(`/customers/${id}/prices`, { prices })
    },

    getStatement: async (id: string, fromDate?: string, toDate?: string): Promise<CustomerStatementDto> => {
        const response = await apiClient.get(`/customers/${id}/statement`, {
            params: { fromDate: fromDate || undefined, toDate: toDate || undefined },
        })
        return response.data
    },

    recordPayment: async (
        id: string,
        request: { amount: number; method: number; provider?: string | null; note?: string | null },
    ): Promise<CustomerPaymentDto> => {
        const response = await apiClient.post(`/customers/${id}/payments`, request)
        return response.data
    },

    cancelPayment: async (id: string, paymentId: string, reason: string): Promise<void> => {
        await apiClient.put(`/customers/${id}/payments/${paymentId}/cancel`, { reason })
    },

    getTodayRegularOrders: async (): Promise<TodayRegularOrderDto[]> => {
        const response = await apiClient.get('/customers/regular-orders/today')
        return response.data
    },

    createRegularOrder: async (customerId: string, request: SaveRegularOrderRequest): Promise<RegularOrderDto> => {
        const response = await apiClient.post(`/customers/${customerId}/regular-orders`, request)
        return response.data
    },

    updateRegularOrder: async (id: string, request: SaveRegularOrderRequest): Promise<RegularOrderDto> => {
        const response = await apiClient.put(`/customers/regular-orders/${id}`, request)
        return response.data
    },

    setRegularOrderActive: async (id: string, isActive: boolean): Promise<void> => {
        await apiClient.put(`/customers/regular-orders/${id}/${isActive ? 'reactivate' : 'deactivate'}`)
    },
}

export default customerApi
