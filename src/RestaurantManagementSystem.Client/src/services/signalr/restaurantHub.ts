
import {
    HubConnection,
    HubConnectionBuilder,
    HubConnectionState,
    LogLevel,
} from '@microsoft/signalr'

const HUB_URL = 'http://localhost:5031/hubs/restaurant'

const connection: HubConnection = new HubConnectionBuilder()
    .withUrl(HUB_URL, {
        accessTokenFactory: () =>
            sessionStorage.getItem('accessToken') ?? '',
    })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Information)
    .build()

let startPromise: Promise<void> | null = null

const reconnectedCallbacks = new Set<() => void>()

connection.onreconnected(() => {
    reconnectedCallbacks.forEach((callback) => callback())
})

export async function startRestaurantHub(): Promise<void> {
    if (connection.state === HubConnectionState.Connected) {
        return
    }

    if (startPromise) {
        return startPromise
    }

    if (connection.state === HubConnectionState.Reconnecting) {
        return
    }

    startPromise = connection.start()
        .catch((error) => {
            console.error('SignalR connection failed:', error)
            throw error
        })
        .finally(() => {
            startPromise = null
        })

    return startPromise
}

export async function stopRestaurantHub(): Promise<void> {
    if (connection.state === HubConnectionState.Disconnected) {
        return
    }

    await connection.stop()
}

export function onKitchenOrderPaid(
    callback: () => void,
): () => void {
    connection.on('KitchenOrderPaid', callback)

    return () => {
        connection.off('KitchenOrderPaid', callback)
    }
}

export function onKitchenOrderStatusChanged(
    callback: () => void,
): () => void {
    connection.on('KitchenOrderStatusChanged', callback)

    return () => {
        connection.off('KitchenOrderStatusChanged', callback)
    }
}

export interface CashierOrderReadyNotification {
    orderId: string
    dailyOrderNumber: number
    status: number
    updatedAtUtc: string
}

export function onCashierOrderReady(
    callback: (notification: CashierOrderReadyNotification) => void,
): () => void {
    connection.on('CashierOrderReady', callback)

    return () => {
        connection.off('CashierOrderReady', callback)
    }
}

export interface HallOrderStatusChangedNotification {
    dailyOrderNumber: number
    status: number
}

export function onHallOrderStatusChanged(
    callback: (notification: HallOrderStatusChangedNotification) => void,
): () => void {
    connection.on('HallOrderStatusChanged', callback)

    return () => {
        connection.off('HallOrderStatusChanged', callback)
    }
}

export function onRestaurantHubReconnected(
    callback: () => void,
): () => void {
    reconnectedCallbacks.add(callback)

    return () => {
        reconnectedCallbacks.delete(callback)
    }
}


