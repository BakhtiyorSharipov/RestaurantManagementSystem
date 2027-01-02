
/** Balance: what the customer owes for orders bought on account, minus what they paid. */
export interface CustomerListDto {
    id: string
    name: string
    phone: string | null
    address: string | null
    allowPayLater: boolean
    creditLimit: number | null
    isActive: boolean
    balance: number
    createdAtUtc: string
}

export interface CustomerPriceDto {
    productId: string
    productName: string
    unit: number
    menuPrice: number
    price: number
    isActive: boolean
}

export interface RegularOrderItemDto {
    productId: string
    productName: string
    unit: number
    quantity: number
    isAvailable: boolean
}

export interface RegularOrderDto {
    id: string
    customerId: string
    customerName: string
    name: string
    /** Bit 0 = Monday … bit 6 = Sunday. */
    daysOfWeek: number
    /** OrderType: 0 dine-in, 1 takeaway, 2 delivery. */
    orderType: number
    note: string | null
    isActive: boolean
    items: RegularOrderItemDto[]
}

export interface CustomerDto extends CustomerListDto {
    notes: string | null
    updatedAtUtc: string | null
    prices: CustomerPriceDto[]
    regularOrders: RegularOrderDto[]
}

export interface TodayRegularOrderDto {
    order: RegularOrderDto
    customerPhone: string | null
    customerAddress: string | null
    /** Today's order already made from it, if any. */
    doneOrderNumber: number | null
}

export interface SaveCustomerRequest {
    name: string
    phone: string | null
    address: string | null
    notes: string | null
    allowPayLater: boolean
    creditLimit: number | null
}

export interface SaveRegularOrderRequest {
    name: string
    daysOfWeek: number
    orderType: number
    note: string | null
    items: { productId: string; quantity: number }[]
}

export interface CustomerPaymentDto {
    id: string
    customerId: string
    amount: number
    method: number
    provider: string | null
    note: string | null
    receivedAtUtc: string
    balance: number
}

/** amount: positive for an order bought on account, negative for a payment. */
export interface CustomerStatementEntryDto {
    atUtc: string
    kind: 'Order' | 'Payment'
    amount: number
    orderId: string | null
    orderNumber: number | null
    paymentId: string | null
    method: number | null
    provider: string | null
    note: string | null
    isCancelled: boolean
}

export interface CustomerStatementDto {
    customerId: string
    customerName: string
    fromDate: string
    toDate: string
    openingBalance: number
    closingBalance: number
    balance: number
    entries: CustomerStatementEntryDto[]
}

export const ALL_DAYS = 0b1111111

/** Bit of today's weekday: Monday = bit 0. */
export const todayBit = (date = new Date()) => 1 << ((date.getDay() + 6) % 7)
