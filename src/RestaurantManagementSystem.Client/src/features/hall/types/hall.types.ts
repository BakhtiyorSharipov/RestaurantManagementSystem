export interface HallActiveOrderResponse {
    dailyOrderNumber: number
    status: number
}

export const HallOrderStatus = {
    Paid: 1,
    Preparing: 2,
    Ready: 3,
} as const