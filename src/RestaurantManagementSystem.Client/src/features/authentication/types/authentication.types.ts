import type { EmployeeRole } from './employee.types'

export interface EmployeeDto {
    id: string
    username: string
    fullName: string
    role: EmployeeRole
}

export interface LoginRequest {
    username: string
    password: string
}

export interface LoginResponse {
    accessToken: string
    expiresAt: string
    employee: EmployeeDto
}

export interface ChangePasswordRequest {
    currentPassword: string
    newPassword: string
    confirmNewPassword: string
}