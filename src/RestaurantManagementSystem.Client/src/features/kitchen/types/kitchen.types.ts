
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
    /** Combo lines: the kitchen products inside, as totals for the line (2 menus = 2 burgers). */
    components?: KitchenComponentResponse[] | null
}

export interface KitchenComponentResponse {
    productName: string
    groupName: string | null
    quantity: number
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
