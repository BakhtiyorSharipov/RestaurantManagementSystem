
export interface KitchenOrderItemOptionResponse {
    optionName: string
    type: number
}

export interface KitchenOrderItemResponse {
    productName: string
    quantity: number
    options: KitchenOrderItemOptionResponse[]
    note: string | null
    unit: number
}

// Today's total per kitchen product ("Strips: 42.5 kg"); done = already ready or completed.
export interface KitchenProductionResponse {
    productId: string
    productName: string
    unit: number
    quantity: number
    done: number
    ordersCount: number
}

export interface KitchenOrderResponse {
    orderId: string
    dailyOrderNumber: number
    orderType: number
    status: number
    items: KitchenOrderItemResponse[]
    createdAtUtc: string
    paidAtUtc: string | null
    tableNumber: string | null
}
