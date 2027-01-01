
export interface ExpenseDto {
    id: string
    expenseCategoryId: string
    expenseCategoryName: string
    amount: number
    description: string | null
    createdBy: string
    createdAt: string
    /** When the money was spent; reports use this date. */
    spentAt: string
}

export interface CreateExpenseRequest {
    expenseCategoryId: string
    amount: number
    description: string | null
    /** Business day (yyyy-MM-dd); empty means now. */
    spentOn?: string | null
}

export interface UpdateExpenseRequest {
    expenseCategoryId: string
    amount: number
    description: string | null
    spentOn: string
}

export interface GetExpensesParams {
    page?: number
    pageSize?: number
    search?: string
    expenseCategoryId?: string
    createdBy?: string
    startDate?: string
    endDate?: string
    minAmount?: number
    maxAmount?: number
}

export interface ExpenseCategoryDto {
    id: string
    name: string
    isActive: boolean
    createdAt: string
}

export interface CreateExpenseCategoryRequest {
    name: string
}

export type UpdateExpenseCategoryRequest =
    CreateExpenseCategoryRequest

export interface GetExpenseCategoriesParams {
    page?: number
    pageSize?: number
    search?: string
    isActive?: boolean
}
