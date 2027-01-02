
import apiClient from './apiClient'

import type {
    CreateOrderRequest,
    CreateOrderResponse,
    UpdateOrderItemsRequest,
    SelectPaymentMethodRequest,
    SelectPaymentMethodResponse,
    ConfirmPaymentRequest,
    ConfirmPaymentResponse,
    GetOrdersParams,
    OrderListItemResponse,
    GetOrderByIdResponse,
    UpdateOrderStatusResponse,
    CancelOrderRequest,
    CancelOrderResponse,
} from '../../features/orders/types/order.types'
import type { KitchenOrderResponse, KitchenProductionResponse } from '../../features/kitchen/types/kitchen.types'
import type { HallActiveOrderResponse } from '../../features/hall/types/hall.types'
import type { PaginationResponse } from '../../types/pagination.types'

const orderApi = {
    createOrder: async (
        request: CreateOrderRequest,
    ): Promise<CreateOrderResponse> => {
        const response = await apiClient.post<CreateOrderResponse>(
            '/orders',
            request,
        )

        return response.data
    },

    selectPaymentMethod: async (
        orderId: string,
        request: SelectPaymentMethodRequest,
    ): Promise<SelectPaymentMethodResponse> => {
        const response = await apiClient.put<SelectPaymentMethodResponse>(
            `/orders/${orderId}/payment-method`,
            request,
        )

        return response.data
    },

    // Corrects an order that is still awaiting payment; it keeps its order number.
    updateItems: async (
        orderId: string,
        request: UpdateOrderItemsRequest,
    ): Promise<CreateOrderResponse> => {
        const response = await apiClient.put<CreateOrderResponse>(
            `/orders/${orderId}/items`,
            request,
        )

        return response.data
    },

    confirmPayment: async (
        orderId: string,
        request: ConfirmPaymentRequest,
    ): Promise<ConfirmPaymentResponse> => {
        const response = await apiClient.put<ConfirmPaymentResponse>(
            `/orders/${orderId}/confirm-payment`,
            request,
        )

        return response.data
    },

    getOrders: async (
        params: GetOrdersParams = {},
    ): Promise<PaginationResponse<OrderListItemResponse>> => {
        const response = await apiClient.get<
            PaginationResponse<OrderListItemResponse>
        >('/orders', {
            params,
        })

        return response.data
    },

    getOrderById: async (
        orderId: string,
    ): Promise<GetOrderByIdResponse> => {
        const response = await apiClient.get<GetOrderByIdResponse>(
            `/orders/${orderId}`,
        )

        return response.data
    },

    startPreparing: async (
        orderId: string,
    ): Promise<UpdateOrderStatusResponse> => {
        const response = await apiClient.put<UpdateOrderStatusResponse>(
            `/orders/${orderId}/start-preparing`,
        )

        return response.data
    },

    markReady: async (
        orderId: string,
    ): Promise<UpdateOrderStatusResponse> => {
        const response = await apiClient.put<UpdateOrderStatusResponse>(
            `/orders/${orderId}/mark-ready`,
        )

        return response.data
    },

    complete: async (
        orderId: string,
    ): Promise<UpdateOrderStatusResponse> => {
        const response = await apiClient.put<UpdateOrderStatusResponse>(
            `/orders/${orderId}/complete`,
        )

        return response.data
    },

    cancel: async (
        orderId: string,
        request: CancelOrderRequest,
    ): Promise<CancelOrderResponse> => {
        const response = await apiClient.put<CancelOrderResponse>(
            `/orders/${orderId}/cancel`,
            request,
        )

        return response.data
    },
    // Today's totals per kitchen product, for planning production.
    getKitchenProduction: async (): Promise<KitchenProductionResponse[]> => {
        const response = await apiClient.get<KitchenProductionResponse[]>(
            '/orders/kitchen/production',
        )

        return response.data
    },

    getActiveKitchenOrders: async (): Promise<KitchenOrderResponse[]> => {
        const response = await apiClient.get<KitchenOrderResponse[]>(
            '/orders/kitchen/active',
        )

        return response.data
    },
    getActiveHallOrders: async (): Promise<HallActiveOrderResponse[]> => {
        const response = await apiClient.get<HallActiveOrderResponse[]>(
            '/orders/hall/active',
        )

        return response.data
    },
}

export default orderApi
