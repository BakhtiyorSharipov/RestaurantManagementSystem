import {
    HubConnection,
    HubConnectionBuilder,
    HubConnectionState,
    LogLevel,
} from '@microsoft/signalr'

const HUB_URL = '/hubs/restaurant'

// Retry quickly at first, then every 15 seconds for as long as it takes. The default policy
// gives up after about 45 seconds, which left kitchen and hall screens silently stale.
const RETRY_DELAYS_MS = [0, 2000, 5000, 10000]
const STEADY_RETRY_MS = 15000

export type RestaurantHubStatus = 'connected' | 'connecting' | 'offline'

const connection: HubConnection = new HubConnectionBuilder()
    .withUrl(HUB_URL, {
        // Read on every (re)connect, so a restart after login uses the new account.
        accessTokenFactory: () =>
            sessionStorage.getItem('accessToken') ?? '',
    })
    .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (context) =>
            RETRY_DELAYS_MS[context.previousRetryCount] ?? STEADY_RETRY_MS,
    })
    .configureLogging(LogLevel.Warning)
    .build()

let startPromise: Promise<void> | null = null
let retryTimer: number | null = null
// True while some screen needs live updates; a deliberate stop clears it.
let wanted = false
let status: RestaurantHubStatus = 'offline'

const reconnectedCallbacks = new Set<() => void>()
const statusCallbacks = new Set<(status: RestaurantHubStatus) => void>()

function setStatus(next: RestaurantHubStatus) {
    if (status === next) {
        return
    }

    status = next
    statusCallbacks.forEach((callback) => callback(next))
}

function notifyReconnected() {
    reconnectedCallbacks.forEach((callback) => callback())
}

function scheduleRetry() {
    if (!wanted || retryTimer !== null) {
        return
    }

    retryTimer = window.setTimeout(() => {
        retryTimer = null
        void connect(true)
    }, STEADY_RETRY_MS / 3)
}

async function connect(isRetry: boolean): Promise<void> {
    if (connection.state !== HubConnectionState.Disconnected) {
        return startPromise ?? undefined
    }

    setStatus('connecting')

    startPromise = connection.start()
        .then(() => {
            setStatus('connected')

            // Screens refetch, because events sent while offline were missed.
            if (isRetry) {
                notifyReconnected()
            }
        })
        .catch((error: unknown) => {
            console.warn('Live updates unavailable, retrying:', error)
            setStatus('offline')
            scheduleRetry()
            throw error
        })
        .finally(() => {
            startPromise = null
        })

    return startPromise
}

connection.onreconnecting(() => setStatus('connecting'))

connection.onreconnected(() => {
    setStatus('connected')
    notifyReconnected()
})

// Automatic reconnect never gives up, so this runs after a deliberate stop or a failed
// handshake (for example, the API restarting during an update).
connection.onclose(() => {
    setStatus('offline')
    scheduleRetry()
})

export async function startRestaurantHub(): Promise<void> {
    wanted = true

    if (connection.state === HubConnectionState.Connected) {
        return
    }

    if (startPromise) {
        return startPromise
    }

    if (connection.state === HubConnectionState.Reconnecting) {
        return
    }

    return connect(false)
}

/**
 * Closes the connection. The server assigns groups (cashier, kitchen) when a connection starts,
 * so this must run on login and logout; the next screen starts it again with the new account.
 */
export async function stopRestaurantHub(): Promise<void> {
    wanted = false

    if (retryTimer !== null) {
        window.clearTimeout(retryTimer)
        retryTimer = null
    }

    if (startPromise) {
        await startPromise.catch(() => undefined)
    }

    if (connection.state !== HubConnectionState.Disconnected) {
        await connection.stop()
    }

    setStatus('offline')
}

export function getRestaurantHubStatus(): RestaurantHubStatus {
    return status
}

export function onRestaurantHubStatus(
    callback: (status: RestaurantHubStatus) => void,
): () => void {
    statusCallbacks.add(callback)

    return () => {
        statusCallbacks.delete(callback)
    }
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
