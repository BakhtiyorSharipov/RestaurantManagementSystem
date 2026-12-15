import type { EmployeeRole } from '../types/employee.types'

export function getDefaultRoute(role: EmployeeRole): string {
    switch (role) {
        case 'SystemAdmin':
        case 'Admin':
            return '/admin'

        case 'Cashier':
            return '/cashier'

        case 'Cook':
            return '/kitchen'
    }
}