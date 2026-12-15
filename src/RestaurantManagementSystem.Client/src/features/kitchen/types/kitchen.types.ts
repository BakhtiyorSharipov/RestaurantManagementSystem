
export interface KitchenOrderItemOptionResponse {
    optionName: string
    type: number
}

export interface KitchenOrderItemResponse {
    productName: string
    quantity: number
    options: KitchenOrderItemOptionResponse[]
}

export interface KitchenOrderResponse {
    orderId: string
    dailyOrderNumber: number
    orderType: number
    status: number
    items: KitchenOrderItemResponse[]
    createdAtUtc: string
    paidAtUtc: string | null
}
