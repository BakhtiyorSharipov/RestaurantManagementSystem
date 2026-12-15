
import apiClient from './apiClient'

import type {
    ExpenseDto,
    CreateExpenseRequest,
    GetExpensesParams,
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
}

export default expenseApi
