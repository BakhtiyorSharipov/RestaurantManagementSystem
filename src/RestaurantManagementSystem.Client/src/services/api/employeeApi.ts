
import apiClient from './apiClient'

import type {
    EmployeeDto,
    CreateEmployeeRequest,
    UpdateEmployeeRequest,
    ChangeEmployeeRoleRequest,
    ResetEmployeePasswordRequest,
    GetEmployeesParams,
} from '../../features/employees/types/employee.types'

import type { PaginationResponse } from '../../types/pagination.types'

const employeeApi = {
    getEmployees: async (
        params: GetEmployeesParams = {},
    ): Promise<PaginationResponse<EmployeeDto>> => {
        const response = await apiClient.get('/employees', {
            params: {
                page: 1,
                pageSize: 20,
                ...params,
            },
        })

        return response.data
    },

    getEmployeeById: async (id: string): Promise<EmployeeDto> => {
        const response = await apiClient.get(`/employees/${id}`)
        return response.data
    },

    createEmployee: async (
        request: CreateEmployeeRequest,
    ): Promise<EmployeeDto> => {
        const response = await apiClient.post('/employees', request)
        return response.data
    },

    updateEmployee: async (
        id: string,
        request: UpdateEmployeeRequest,
    ): Promise<EmployeeDto> => {
        const response = await apiClient.put(`/employees/${id}`, request)
        return response.data
    },

    changeEmployeeRole: async (
        id: string,
        request: ChangeEmployeeRoleRequest,
    ): Promise<EmployeeDto> => {
        const response = await apiClient.put(`/employees/${id}/role`, request)
        return response.data
    },

    deactivateEmployee: async (id: string): Promise<void> => {
        await apiClient.put(`/employees/${id}/deactivate`)
    },

    reactivateEmployee: async (id: string): Promise<void> => {
        await apiClient.put(`/employees/${id}/reactivate`)
    },

    resetEmployeePassword: async (
        id: string,
        request: ResetEmployeePasswordRequest,
    ): Promise<void> => {
        await apiClient.put(`/employees/${id}/reset-password`, request)
    },
}

export default employeeApi
