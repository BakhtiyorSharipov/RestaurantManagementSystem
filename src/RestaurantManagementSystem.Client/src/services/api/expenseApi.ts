
import apiClient from './apiClient'

import type {
    ExpenseDto,
    CreateExpenseRequest,
    GetExpensesParams,
    UpdateExpenseRequest,
} from '../../features/expenses/types/expense.types'

import type { PaginationResponse } from '../../types/pagination.types'

const expenseApi = {
    getExpenses: async (
        params: GetExpensesParams = {},
    ): Promise<PaginationResponse<ExpenseDto>> => {
        const response = await apiClient.get('/expenses', {
            params: {
                page: 1,
                pageSize: 20,
                ...params,
            },
        })

        return response.data
    },

    getExpenseById: async (id: string): Promise<ExpenseDto> => {
        const response = await apiClient.get(`/expenses/${id}`)
        return response.data
    },

    createExpense: async (
        request: CreateExpenseRequest,
    ): Promise<ExpenseDto> => {
        const response = await apiClient.post('/expenses', request)
        return response.data
    },

    updateExpense: async (
        id: string,
        request: UpdateExpenseRequest,
    ): Promise<ExpenseDto> => {
        const response = await apiClient.put(`/expenses/${id}`, request)
        return response.data
    },

    // Hidden everywhere; the server keeps who deleted it and when.
    deleteExpense: async (id: string): Promise<void> => {
        await apiClient.delete(`/expenses/${id}`)
    },
}

export default expenseApi
