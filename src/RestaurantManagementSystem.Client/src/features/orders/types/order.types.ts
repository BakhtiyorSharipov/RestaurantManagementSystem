
// Enums represented as strings in frontend selections
export type OrderType = 'DineIn' | 'Takeaway' | 'Delivery'

export type PaymentMethod = 'Cash' | 'QR'

export type OrderStatus =
    | 'PendingPayment'
    | 'Paid'
    | 'Preparing'
    | 'Ready'
    | 'Completed'
    | 'Cancelled'

export type PaymentStatus =
    | 'Pending'
    | 'Succeeded'
    | 'Failed'

// Numeric enum mappings used by the backend API
export const OrderTypeValue: Record<OrderType, number> = {
    DineIn: 0,
    Takeaway: 1,
    Delivery: 2,
}

export const PaymentMethodValue: Record<PaymentMethod, number> = {
    Cash: 0,
    QR: 1,
}

export const OrderStatusValue: Record<OrderStatus, number> = {
    PendingPayment: 0,
    Paid: 1,
    Preparing: 2,
    Ready: 3,
    Completed: 4,
    Cancelled: 5,
}

export const PaymentStatusValue: Record<PaymentStatus, number> = {
    Pending: 0,
    Succeeded: 1,
    Failed: 2,
}

// Labels for displaying backend order statuses
export const OrderStatusLabel: Record<number, string> = {
    0: 'Pending Payment',
    1: 'Paid',
    2: 'Preparing',
    3: 'Ready',
    4: 'Completed',
    5: 'Cancelled',
}

// Create order
export interface CreateOrderItemOptionRequest {
    productOptionId: string
}

export interface CreateOrderItemRequest {
    productId: string
    quantity: number
    options: CreateOrderItemOptionRequest[]
}

export interface CreateOrderRequest {
    orderType: number
    customerName: string | null
    customerPhone: string | null
    deliveryAddress: string | null
    deliveryInstructions: string | null
    items: CreateOrderItemRequest[]
    /** Same value on a retry returns the order already created instead of a duplicate. */
    clientRequestId?: string
}

export interface CreateOrderItemOptionResponse {
    optionName: string
    type: number
    additionalPrice: number
}

export interface CreateOrderItemResponse {
    productId: string
    productName: string
    unitPrice: number
    quantity: number
    lineTotal: number
    sendToKitchen: boolean
    options: CreateOrderItemOptionResponse[]
}

export interface CreateOrderPaymentResponse {
    method: number | null
    status: number
    amount: number
}

export interface CreateOrderResponse {
    id: string
    dailyOrderNumber: number
    orderType: number
    status: number
    totalAmount: number
    items: CreateOrderItemResponse[]
    payment: CreateOrderPaymentResponse
    createdAtUtc: string
}

// Select payment method
export interface SelectPaymentMethodRequest {
    method: number
}

export interface SelectPaymentMethodResponse {
    orderId: string
    paymentId: string
    method: number
    status: number
    amount: number
}

// Confirm payment
export interface ConfirmPaymentRequest {
    transactionReference: string | null
}

export interface ConfirmPaymentResponse {
    orderId: string
    paymentId: string
    orderStatus: number
    paymentStatus: number
    method: number
    amount: number
    paidAtUtc: string
}

// Orders list
export interface OrderListItemResponse {
    id: string
    dailyOrderNumber: number
    orderType: number
    status: number
    totalAmount: number
    customerName: string | null
    customerPhone: string | null
    createdAtUtc: string
    paidAtUtc: string | null
}

export interface GetOrdersParams {
    page?: number
    pageSize?: number
    status?: number
    orderType?: number
    startDate?: string
    endDate?: string
    search?: string
}

// Order details
export interface GetOrderItemOptionResponse {
    optionName: string
    type: number
    additionalPrice: number
}

export interface GetOrderItemResponse {
    productId: string
    productName: string
    unitPrice: number
    unitCost: number
    quantity: number
    lineTotal: number
    sendToKitchen: boolean
    options: GetOrderItemOptionResponse[]
}

export interface GetOrderPaymentResponse {
    method: number | null
    status: number
    amount: number
    transactionReference: string | null
    createdAtUtc: string
    confirmedAtUtc: string | null
}

export interface GetOrderByIdResponse {
    id: string
    dailyOrderNumber: number
    businessDate: string
    orderType: number
    status: number
    totalAmount: number
    customerName: string | null
    customerPhone: string | null
    deliveryAddress: string | null
    deliveryInstructions: string | null
    items: GetOrderItemResponse[]
    payment: GetOrderPaymentResponse | null
    createdAtUtc: string
    paidAtUtc: string | null
    completedAtUtc: string | null
    cancelledAtUtc: string | null
    cancellationReason: string | null
}

// Update order status
export interface UpdateOrderStatusResponse {
    orderId: string
    dailyOrderNumber: number
    status: number
    updatedAtUtc: string
}

// Cancel order
export interface CancelOrderRequest {
    cancellationReason: string | null
    /** The server refuses if the order was paid in the meantime. */
    onlyIfUnpaid?: boolean
}

export interface CancelOrderResponse {
    orderId: string
    dailyOrderNumber: number
    status: number
    cancellationReason: string | null
    cancelledAtUtc: string
}
