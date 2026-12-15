
export const EmployeeRoleValue = {
    SystemAdmin: 0,
    Admin: 1,
    Cashier: 2,
    Cook: 3,
} as const

export type EmployeeRole =
    (typeof EmployeeRoleValue)[keyof typeof EmployeeRoleValue]

export type EmployeeRoleName = keyof typeof EmployeeRoleValue

export interface EmployeeDto {
    id: string
    username: string
    fullName: string
    role: EmployeeRoleName
    isActive: boolean
}

export interface CreateEmployeeRequest {
    username: string
    fullName: string
    password: string
    role: EmployeeRole
}

export interface UpdateEmployeeRequest {
    username: string
    fullName: string
}

export interface ChangeEmployeeRoleRequest {
    role: EmployeeRole
}

export interface ResetEmployeePasswordRequest {
    newPassword: string
}

export interface GetEmployeesParams {
    page?: number
    pageSize?: number
    search?: string
    role?: EmployeeRole
    isActive?: boolean
}
