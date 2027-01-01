
import apiClient from './apiClient'

import type {
    LoginRequest,
    LoginResponse,
    EmployeeDto,
    ChangePasswordRequest,
} from '../../features/authentication/types/authentication.types'

const authenticationApi = {
    login: async (request: LoginRequest): Promise<LoginResponse> => {
        const response = await apiClient.post<LoginResponse>(
            '/authentication/login',
            request,
        )

        return response.data
    },

    // "Stay signed in": a new token before the current one ends.
    refresh: async (): Promise<LoginResponse> => {
        const response = await apiClient.post<LoginResponse>('/authentication/refresh')
        return response.data
    },

    getCurrentUser: async (): Promise<EmployeeDto> => {
        const response = await apiClient.get<EmployeeDto>(
            '/authentication/me',
        )

        return response.data
    },

    changePassword: async (
        request: ChangePasswordRequest,
    ): Promise<void> => {
        await apiClient.post(
            '/authentication/change-password',
            request,
        )
    },
}

export default authenticationApi
