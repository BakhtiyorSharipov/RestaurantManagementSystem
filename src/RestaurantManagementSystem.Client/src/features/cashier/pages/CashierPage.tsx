
import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import {
    Search,
    RefreshCw,
    Utensils,
    ShoppingBag,
    Truck,
    CheckCircle,
    Bell,
    Volume2,
    VolumeX,
    Package,
    X,
} from 'lucide-react'

import categoryApi from '../../../services/api/categoryApi'
import productApi from '../../../services/api/productApi'
import orderApi from '../../../services/api/orderApi'

import {
    startRestaurantHub,
    onCashierOrderReady,
} from '../../../services/signalr/restaurantHub'

import {
    enableNotificationSound,
    playNotificationSound,
    getNotificationSoundPreference,
    saveNotificationSoundPreference,
} from '../../../services/notifications/notificationSound'

import { getImageUrl } from '../../../utils/imageUtils'

import type { CategoryDto } from '../../categories/types/category.types'
import type { ProductListDto } from '../../products/types/product.types'
import type {
    CartItem,
    CartItemOption,
    CartItemAvailableOption,
} from '../types/cart.types'

import type {
    OrderType,
    PaymentMethod,
    CreateOrderRequest,
    CreateOrderResponse,
    SelectPaymentMethodResponse,
    ConfirmPaymentResponse,
} from '../../orders/types/order.types'

import {
    OrderTypeValue,
    PaymentMethodValue,
} from '../../orders/types/order.types'

import OrderCart from '../components/OrderCart'
import { getApiErrorMessage } from '../../../utils/apiError'
import LiveStatusBadge from '../../../components/status/LiveStatusBadge'
import { fetchAllPages } from '../../../services/api/pagination'
import { newRequestId } from '../../../utils/requestId'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import SoundUnlockBanner from '../../../components/status/SoundUnlockBanner'

function CashierPage() {
    const { t } = useTranslation()

    const [categories, setCategories] = useState<CategoryDto[]>([])
    const [products, setProducts] = useState<ProductListDto[]>([])
    const [cartItems, setCartItems] = useState<CartItem[]>([])

    const [selectedCategoryId, setSelectedCategoryId] = useState<string | null>(null)
    const [search, setSearch] = useState('')

    const [orderType, setOrderType] = useState<OrderType>('Takeaway')
    const [customerName, setCustomerName] = useState('')
    const [customerPhone, setCustomerPhone] = useState('')
    const [deliveryAddress, setDeliveryAddress] = useState('')
    const [deliveryInstructions, setDeliveryInstructions] = useState('')

    const [isLoading, setIsLoading] = useState(true)
    const [error, setError] = useState<string | null>(null)

    const [isSubmitting, setIsSubmitting] = useState(false)
    const [submitError, setSubmitError] = useState<string | null>(null)
    const [createdOrder, setCreatedOrder] = useState<CreateOrderResponse | null>(null)

    const [isSelectingPaymentMethod, setIsSelectingPaymentMethod] = useState(false)
    const [selectedPayment, setSelectedPayment] =
        useState<SelectPaymentMethodResponse | null>(null)
    const [paymentError, setPaymentError] = useState<string | null>(null)

    const [isConfirmingPayment, setIsConfirmingPayment] = useState(false)
    const [confirmationError, setConfirmationError] = useState<string | null>(null)
    const [confirmedPayment, setConfirmedPayment] =
        useState<ConfirmPaymentResponse | null>(null)

    const [isSoundEnabled, setIsSoundEnabled] = useState(
        getNotificationSoundPreference,
    )

    const [customizingCartItemId, setCustomizingCartItemId] =
        useState<string | null>(null)
    const [selectedOptionIds, setSelectedOptionIds] = useState<string[]>([])

    const supportsDesktopNotifications =
        typeof Notification !== 'undefined'

    const [notificationPermission, setNotificationPermission] =
        useState<NotificationPermission>(() =>
            typeof Notification !== 'undefined'
                ? Notification.permission
                : 'denied',
        )

    // Latest values for code that runs after an await (see discardPendingOrder and addToCart).
    const createdOrderRef = useRef(createdOrder)
    const confirmedPaymentRef = useRef(confirmedPayment)
    const isBusyRef = useRef(false)
    const orderRequestIdRef = useRef<string | null>(null)
    const isBusy = isSubmitting || isSelectingPaymentMethod || isConfirmingPayment

    useEffect(() => {
        createdOrderRef.current = createdOrder
        confirmedPaymentRef.current = confirmedPayment
        isBusyRef.current = isBusy
    }, [createdOrder, confirmedPayment, isBusy])

    const customizingCartItem = cartItems.find(
        (item) => item.id === customizingCartItemId,
    )

    // Load the whole menu: every page of categories and products.
    const [menuLoadCount, setMenuLoadCount] = useState(0)

    const loadMenu = useCallback(async () => {
        try {
            setIsLoading(true)
            setError(null)

            const [allCategories, allProducts] = await Promise.all([
                fetchAllPages((page) => categoryApi.getCategories({ page })),
                fetchAllPages((page) => productApi.getProducts({ page })),
            ])

            setCategories(allCategories)
            setProducts(allProducts)
        } catch (menuError) {
            setError(getApiErrorMessage(menuError, t('cashier.loadError')))
        } finally {
            setIsLoading(false)
        }
    // menuLoadCount lets Retry run the loader again.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [t, menuLoadCount])

    useLoadEffect(loadMenu)

    // SignalR cashier notifications.
    useEffect(() => {
        let isActive = true

        const unsubscribeReady = onCashierOrderReady((notification) => {
            if (!isActive || notification.status !== 3) {
                return
            }

            if (isSoundEnabled) {
                void playNotificationSound('order-ready')
            }

            if (
                supportsDesktopNotifications &&
                notificationPermission === 'granted'
            ) {
                try {
                    const desktopNotification = new Notification(
                        t('cashier.readyNotificationTitle'),
                        {
                            body: t('cashier.readyNotificationBody', {
                                orderNumber: notification.dailyOrderNumber,
                            }),
                        },
                    )

                    desktopNotification.onclick = () => {
                        window.focus()
                        desktopNotification.close()
                    }
                } catch (notificationError) {
                    console.error(
                        'Could not show desktop notification:',
                        notificationError,
                    )
                }
            }

            setCreatedOrder((currentOrder) =>
                currentOrder?.id === notification.orderId
                    ? {
                        ...currentOrder,
                        status: notification.status,
                    }
                    : currentOrder,
            )

            setConfirmedPayment((currentPayment) =>
                currentPayment?.orderId === notification.orderId
                    ? {
                        ...currentPayment,
                        orderStatus: notification.status,
                    }
                    : currentPayment,
            )
        })

        void startRestaurantHub().catch((hubError) => {
            console.error('Could not connect to restaurant hub:', hubError)
        })

        return () => {
            isActive = false
            unsubscribeReady()
        }
    }, [
        isSoundEnabled,
        notificationPermission,
        supportsDesktopNotifications,
        t,
    ])

    // Filter products.
    const filteredProducts = useMemo(() => {
        const normalizedSearch = search.trim().toLowerCase()

        return products.filter((product) => {
            const matchesCategory =
                selectedCategoryId === null ||
                product.categoryId === selectedCategoryId

            const matchesSearch = product.name
                .toLowerCase()
                .includes(normalizedSearch)

            return matchesCategory && matchesSearch
        })
    }, [products, selectedCategoryId, search])

    const formatCurrency = (amount: number) =>
        new Intl.NumberFormat('tg-TJ', {
            style: 'currency',
            currency: 'TJS',
        }).format(amount)

    const getOrderStatus = (status: number) => {
        const statusKey: Record<number, string> = {
            0: 'pendingPayment',
            1: 'paid',
            2: 'preparing',
            3: 'ready',
            4: 'completed',
            5: 'cancelled',
        }

        const key = statusKey[status]

        return key
            ? t(`orders.statuses.${key}`)
            : t('cashier.unknown')
    }

    const getPaymentStatus = (status: number) => {
        switch (status) {
            case 0:
                return t('cashier.paymentPending')
            case 1:
                return t('cashier.paymentSucceeded')
            case 2:
                return t('cashier.paymentFailed')
            default:
                return t('cashier.unknown')
        }
    }

    // Notification handlers.
    const handleToggleSound = async () => {
        if (isSoundEnabled) {
            saveNotificationSoundPreference(false)
            setIsSoundEnabled(false)
            return
        }

        try {
            await enableNotificationSound()

            saveNotificationSoundPreference(true)
            setIsSoundEnabled(true)
        } catch (error) {
            console.error('Failed to enable hall notification sound:', error)
        }
    }

    const handleEnableDesktopNotifications = async () => {
        if (!supportsDesktopNotifications) return

        try {
            const permission = await Notification.requestPermission()
            setNotificationPermission(permission)
        } catch (notificationError) {
            console.error(
                'Could not enable desktop notifications:',
                notificationError,
            )
        }
    }

    // Reset order and payment information.
    // Changing the cart after an order was created starts a new order. If the old one was never
    // paid, cancel it on the server, so it does not stay "awaiting payment" with nobody to finish it.
    // Reads the latest state (not the render's copy), because it runs after awaits.
    const discardPendingOrder = () => {
        const order = createdOrderRef.current

        if (order && !confirmedPaymentRef.current) {
            void orderApi
                // The server refuses if the payment went through meanwhile, so a slow
                // "confirm payment" can never be cancelled by this.
                .cancel(order.id, {
                    cancellationReason: 'Cart changed before payment',
                    onlyIfUnpaid: true,
                })
                .catch((cancelError) => {
                    console.warn('Could not cancel the unpaid order:', order.id, cancelError)
                    setSubmitError(t('cashier.unpaidOrderNotCancelled', {
                        orderNumber: order.dailyOrderNumber,
                    }))
                })
        }

        resetCreatedOrder()
    }

    const resetCreatedOrder = () => {
        setCreatedOrder(null)
        setSubmitError(null)
        // The next order is a new attempt.
        orderRequestIdRef.current = null

        setSelectedPayment(null)
        setPaymentError(null)

        setConfirmedPayment(null)
        setConfirmationError(null)
    }

    // Add product to cart.
    const addToCart = async (product: ProductListDto) => {
        // Never start the next order while the current one is being created or paid.
        if (isBusyRef.current) {
            return
        }

        try {
            const details = await productApi.getProductById(product.id)

            if (isBusyRef.current) {
                return
            }

            const availableOptions: CartItemAvailableOption[] =
                details.options.map((option) => ({
                    id: option.id,
                    name: option.name,
                    type: option.type,
                    additionalPrice: option.additionalPrice,
                }))

            discardPendingOrder()

            setCartItems((currentItems) => [
                ...currentItems,
                {
                    // Cart rows are local UI keys. randomUUID requires HTTPS on LAN devices.
                    id: crypto.getRandomValues(new Uint32Array(4)).join('-'),
                    productId: product.id,
                    name: product.name,
                    basePrice: product.price,
                    price: product.price,
                    sendToKitchen: product.sendToKitchen,
                    quantity: 1,
                    options: [],
                    availableOptions,
                },
            ])
        } catch (productError) {
            console.error('Could not load product details:', productError)
            setSubmitError(t('cashier.loadProductOptionsError'))
        }
    }

    // Quantity handlers.
    const increaseQuantity = (cartItemId: string) => {
        discardPendingOrder()

        setCartItems((items) =>
            items.map((item) =>
                item.id === cartItemId
                    ? { ...item, quantity: item.quantity + 1 }
                    : item,
            ),
        )
    }

    const decreaseQuantity = (cartItemId: string) => {
        discardPendingOrder()

        setCartItems((items) =>
            items
                .map((item) =>
                    item.id === cartItemId
                        ? { ...item, quantity: item.quantity - 1 }
                        : item,
                )
                .filter((item) => item.quantity > 0),
        )
    }

    const removeFromCart = (cartItemId: string) => {
        discardPendingOrder()

        setCartItems((items) =>
            items.filter((item) => item.id !== cartItemId),
        )

        if (customizingCartItemId === cartItemId) {
            setCustomizingCartItemId(null)
            setSelectedOptionIds([])
        }
    }

    const clearCart = () => {
        discardPendingOrder()
        setCartItems([])
        setCustomizingCartItemId(null)
        setSelectedOptionIds([])
    }

    // Open customization modal.
    const openCustomization = (cartItemId: string) => {
        const item = cartItems.find(
            (cartItem) => cartItem.id === cartItemId,
        )

        if (!item) return

        setSelectedOptionIds(
            item.options.map((option) => option.productOptionId),
        )

        setCustomizingCartItemId(cartItemId)
    }

    // Toggle product option.
    const toggleOption = (optionId: string) => {
        setSelectedOptionIds((currentIds) =>
            currentIds.includes(optionId)
                ? currentIds.filter((id) => id !== optionId)
                : [...currentIds, optionId],
        )
    }

    // Save customization.
    const saveCustomization = () => {
        if (!customizingCartItem) return

        const selectedOptions: CartItemOption[] =
            customizingCartItem.availableOptions
                .filter((option) => selectedOptionIds.includes(option.id))
                .map((option) => ({
                    productOptionId: option.id,
                    name: option.name,
                    type: option.type,
                    additionalPrice: option.additionalPrice,
                }))

        const additionalPrice = selectedOptions
            .filter((option) => option.type === 2)
            .reduce(
                (total, option) => total + option.additionalPrice,
                0,
            )

        setCartItems((items) =>
            items.map((item) =>
                item.id === customizingCartItemId
                    ? {
                        ...item,
                        options: selectedOptions,
                        price: item.basePrice + additionalPrice,
                    }
                    : item,
            ),
        )

        discardPendingOrder()
        setCustomizingCartItemId(null)
        setSelectedOptionIds([])
    }

    const closeCustomization = () => {
        setCustomizingCartItemId(null)
        setSelectedOptionIds([])
    }

    // Select payment method.
    const handleSelectPaymentMethod = async (method: PaymentMethod) => {
        if (!createdOrder || isSelectingPaymentMethod || selectedPayment) {
            return
        }

        try {
            setIsSelectingPaymentMethod(true)
            setPaymentError(null)

            const response = await orderApi.selectPaymentMethod(
                createdOrder.id,
                {
                    method: PaymentMethodValue[method],
                },
            )

            setSelectedPayment(response)
        } catch (paymentSelectionError) {
            setPaymentError(
                getApiErrorMessage(
                    paymentSelectionError,
                    t('cashier.selectPaymentError'),
                ),
            )
        } finally {
            setIsSelectingPaymentMethod(false)
        }
    }

    // Confirm payment.
    const handleConfirmPayment = async () => {
        if (
            !createdOrder ||
            !selectedPayment ||
            isConfirmingPayment ||
            confirmedPayment
        ) {
            return
        }

        try {
            setIsConfirmingPayment(true)
            setConfirmationError(null)

            const response = await orderApi.confirmPayment(
                createdOrder.id,
                {
                    transactionReference: null,
                },
            )

            setConfirmedPayment(response)

            setCreatedOrder((currentOrder) =>
                currentOrder
                    ? {
                        ...currentOrder,
                        status: response.orderStatus,
                    }
                    : null,
            )
        } catch (paymentConfirmationError) {
            // On bad Wi-Fi the payment may have gone through while the answer was lost.
            // Check the order's real state before asking the cashier to try again.
            try {
                const order = await orderApi.getOrderById(createdOrder.id)

                if (order.payment?.status === 1) {
                    setConfirmedPayment({
                        orderId: order.id,
                        paymentId: selectedPayment.paymentId,
                        orderStatus: order.status,
                        paymentStatus: order.payment.status,
                        method: order.payment.method ?? selectedPayment.method,
                        amount: order.payment.amount,
                        paidAtUtc: order.paidAtUtc ?? order.payment.confirmedAtUtc ?? '',
                    })
                    setCreatedOrder((currentOrder) =>
                        currentOrder ? { ...currentOrder, status: order.status } : null,
                    )
                    return
                }
            } catch {
                // Still offline; show the original error below.
            }

            setConfirmationError(
                getApiErrorMessage(
                    paymentConfirmationError,
                    t('cashier.confirmPaymentError'),
                ),
            )
        } finally {
            setIsConfirmingPayment(false)
        }
    }

    // Create order.
    const handleCreateOrder = async () => {
        if (cartItems.length === 0 || isSubmitting) return

        setSubmitError(null)
        setCreatedOrder(null)
        setSelectedPayment(null)
        setPaymentError(null)
        setConfirmedPayment(null)
        setConfirmationError(null)

        if (orderType === 'Delivery') {
            if (!customerName.trim()) {
                setSubmitError(t('cashier.customerNameRequired'))
                return
            }

            if (!customerPhone.trim()) {
                setSubmitError(t('cashier.customerPhoneRequired'))
                return
            }

            if (!deliveryAddress.trim()) {
                setSubmitError(t('cashier.deliveryAddressRequired'))
                return
            }
        }

        const request: CreateOrderRequest = {
            orderType: OrderTypeValue[orderType],
            customerName: orderType === 'DineIn'
                ? null
                : customerName.trim() || null,
            customerPhone: orderType === 'DineIn'
                ? null
                : customerPhone.trim() || null,
            deliveryAddress: orderType === 'Delivery'
                ? deliveryAddress.trim()
                : null,
            deliveryInstructions: orderType === 'Delivery'
                ? deliveryInstructions.trim() || null
                : null,
            items: cartItems.map((item) => ({
                productId: item.productId,
                quantity: item.quantity,
                options: item.options.map((option) => ({
                    productOptionId: option.productOptionId,
                })),
            })),
        }

        // Reused on every retry of this cart, so a lost reply cannot create a second order.
        orderRequestIdRef.current ??= newRequestId()

        try {
            setIsSubmitting(true)

            const response = await orderApi.createOrder({
                ...request,
                clientRequestId: orderRequestIdRef.current,
            })

            setCreatedOrder(response)
            setCartItems([])

            setCustomerName('')
            setCustomerPhone('')
            setDeliveryAddress('')
            setDeliveryInstructions('')
        } catch (orderError) {
            setSubmitError(
                getApiErrorMessage(
                    orderError,
                    t('cashier.createOrderError'),
                ),
            )
        } finally {
            setIsSubmitting(false)
        }
    }

    if (isLoading) {
        return (
            <div className="flex h-full min-h-0 items-center justify-center">
                <p className="text-text-secondary">
                    {t('cashier.loadingProducts')}
                </p>
            </div>
        )
    }

    if (error) {
        return (
            <div className="flex h-full min-h-0 flex-col items-center justify-center gap-4">
                <p className="text-red-500">{error}</p>

                <button
                    type="button"
                    onClick={() => setMenuLoadCount((count) => count + 1)}
                    className="flex items-center gap-2 rounded-lg bg-brand-yellow px-4 py-2 font-semibold text-black"
                >
                    <RefreshCw size={16} />
                    {t('cashier.retry')}
                </button>
            </div>
        )
    }

    return (
        <div className="flex h-full min-h-0 flex-col gap-4 overflow-hidden">
            <LiveStatusBadge />
            <SoundUnlockBanner isSoundEnabled={isSoundEnabled} />
            {/* Header */}
            <div className="flex shrink-0 flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
                <div>
                    <h1 className="text-2xl font-bold">
                        {t('cashier.title')}
                    </h1>

                    <p className="mt-1 text-sm text-text-secondary">
                        {t('cashier.description')}
                    </p>
                </div>

                {/* Notification controls */}
                <div className="flex flex-wrap items-center gap-2">
                    <button
                        type="button"
                        onClick={handleToggleSound}
                        className="inline-flex items-center gap-2 rounded-lg border border-white/10 bg-surface px-3 py-2 text-sm font-medium transition hover:bg-surface-light"
                    >
                        {isSoundEnabled ? (
                            <Volume2 className="h-4 w-4 text-green-400" />
                        ) : (
                            <VolumeX className="h-4 w-4" />
                        )}

                        {isSoundEnabled
                            ? t('cashier.disableSound')
                            : t('cashier.enableSound')}
                    </button>

                    <button
                        type="button"
                        onClick={handleEnableDesktopNotifications}
                        disabled={
                            !supportsDesktopNotifications ||
                            notificationPermission !== 'default'
                        }
                        className="inline-flex items-center gap-2 rounded-lg border border-white/10 bg-surface px-3 py-2 text-sm font-medium transition hover:bg-surface-light disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <Bell
                            className={`h-4 w-4 ${
                                notificationPermission === 'granted'
                                    ? 'text-green-400'
                                    : ''
                            }`}
                        />

                        {!supportsDesktopNotifications
                            ? t('cashier.desktopNotificationsUnsupported')
                            : notificationPermission === 'granted'
                                ? t('cashier.desktopNotificationsEnabled')
                                : notificationPermission === 'denied'
                                    ? t('cashier.desktopNotificationsBlocked')
                                    : t('cashier.enableDesktopNotifications')}
                    </button>
                </div>
            </div>

            {/* Main POS layout */}
            <div className="grid min-h-0 flex-1 grid-cols-1 gap-4 overflow-hidden xl:grid-cols-[minmax(0,1fr)_380px]">

                {/* Products section */}
                <div className="flex min-h-0 min-w-0 flex-col gap-4 overflow-hidden">

                    {/* Search */}
                    <div className="relative max-w-md shrink-0">
                        <Search
                            size={18}
                            className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary"
                        />

                        <input
                            type="text"
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            placeholder={t('cashier.searchProducts')}
                            className="w-full rounded-xl border border-white/10 bg-surface py-3 pl-10 pr-4 text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                        />
                    </div>

                    {/* Categories */}
                    <div className="flex shrink-0 gap-3 overflow-x-auto pb-2">
                        <button
                            type="button"
                            onClick={() => setSelectedCategoryId(null)}
                            className={`shrink-0 rounded-xl px-5 py-3 font-semibold transition ${
                                selectedCategoryId === null
                                    ? 'bg-brand-yellow text-black'
                                    : 'bg-surface text-text-secondary hover:bg-surface-light'
                            }`}
                        >
                            {t('cashier.allProducts')}
                        </button>

                        {categories.map((category) => (
                            <button
                                key={category.id}
                                type="button"
                                onClick={() => setSelectedCategoryId(category.id)}
                                className={`shrink-0 rounded-xl px-5 py-3 font-semibold transition ${
                                    selectedCategoryId === category.id
                                        ? 'bg-brand-yellow text-black'
                                        : 'bg-surface text-text-secondary hover:bg-surface-light'
                                }`}
                            >
                                {category.name}
                            </button>
                        ))}
                    </div>

                    {/* Products */}
                    {filteredProducts.length === 0 ? (
                        <div className="flex min-h-0 flex-1 items-center justify-center rounded-xl bg-surface">
                            <p className="text-text-secondary">
                                {t('cashier.noProducts')}
                            </p>
                        </div>
                    ) : (
                        <div className="grid min-h-0 flex-1 grid-cols-2 auto-rows-max gap-5 overflow-y-auto overscroll-contain pb-4 2xl:grid-cols-3">
                            {filteredProducts.map((product) => {
                                const imageUrl = getImageUrl(product.imageUrl)

                                return (
                                    <button
                                        key={product.id}
                                        type="button"
                                        onClick={() => void addToCart(product)}
                                        disabled={isBusy}
                                        className="flex flex-col justify-between overflow-hidden rounded-xl border border-white/5 bg-surface text-left transition hover:border-brand-yellow/50 hover:bg-surface-light active:scale-[0.98]"
                                    >
                                        <div className="w-full">
                                            {imageUrl ? (
                                                <img
                                                    src={imageUrl}
                                                    alt={product.name}
                                                    loading="lazy"
                                                    onError={(event) => {
                                                        event.currentTarget.style.display = 'none'
                                                        const placeholder =
                                                            event.currentTarget.nextElementSibling as HTMLElement | null

                                                        if (placeholder) {
                                                            placeholder.classList.remove('hidden')
                                                        }
                                                    }}
                                                    className="h-44 w-full object-cover"
                                                />
                                            ) : null}

                                            <div
                                                className={`flex h-32 w-full items-center justify-center bg-background text-text-secondary ${
                                                    imageUrl ? 'hidden' : ''
                                                }`}
                                            >
                                                <Package size={32} />
                                            </div>

                                            <div className="p-4">
                                                <h3 className="font-semibold text-text-primary">
                                                    {product.name}
                                                </h3>

                                                <p className="mt-1 text-xs text-text-secondary">
                                                    {product.categoryName}
                                                </p>
                                            </div>
                                        </div>

                                        <p className="px-4 pb-4 font-bold text-brand-yellow">
                                            {formatCurrency(product.price)}
                                        </p>
                                    </button>
                                )
                            })}
                        </div>
                    )}
                </div>

                {/* Order section */}
                {/* Order section */}

                {/* Order section */}
                <div className="flex min-h-0 min-w-0 flex-col gap-3 overflow-hidden">

                    {/* Fixed Order Type */}
                    <div className="shrink-0 space-y-3 rounded-xl bg-surface p-4">
                        <h2 className="text-sm font-semibold">
                            {t('cashier.orderType')}
                        </h2>

                        <div className="grid grid-cols-3 gap-2">
                            <button
                                type="button"
                                onClick={() => setOrderType('DineIn')}
                                className={`flex flex-col items-center gap-2 rounded-xl border p-3 text-sm transition ${
                                    orderType === 'DineIn'
                                        ? 'border-brand-yellow bg-brand-yellow/10 text-brand-yellow'
                                        : 'border-white/10 text-text-secondary hover:bg-surface-light'
                                }`}
                            >
                                <Utensils size={20} />
                                {t('cashier.dineIn')}
                            </button>

                            <button
                                type="button"
                                onClick={() => setOrderType('Takeaway')}
                                className={`flex flex-col items-center gap-2 rounded-xl border p-3 text-sm transition ${
                                    orderType === 'Takeaway'
                                        ? 'border-brand-yellow bg-brand-yellow/10 text-brand-yellow'
                                        : 'border-white/10 text-text-secondary hover:bg-surface-light'
                                }`}
                            >
                                <ShoppingBag size={20} />
                                {t('cashier.takeaway')}
                            </button>

                            <button
                                type="button"
                                onClick={() => setOrderType('Delivery')}
                                className={`flex flex-col items-center gap-2 rounded-xl border p-3 text-sm transition ${
                                    orderType === 'Delivery'
                                        ? 'border-brand-yellow bg-brand-yellow/10 text-brand-yellow'
                                        : 'border-white/10 text-text-secondary hover:bg-surface-light'
                                }`}
                            >
                                <Truck size={20} />
                                {t('cashier.delivery')}
                            </button>
                        </div>
                    </div>

                    {/* Everything below Order Type scrolls together */}
                    <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain">

                        <div className="space-y-3 pb-3">

                            {/* Created order success */}
                            {createdOrder && (
                                <div className="rounded-xl border border-green-500/30 bg-green-500/10 p-4">
                                    <div className="flex items-center gap-2 text-green-500">
                                        <CheckCircle size={20} />
                                        <span className="font-semibold">
                            {t('cashier.orderCreated')}
                        </span>
                                    </div>

                                    <p className="mt-2 text-sm text-text-primary">
                                        {t('cashier.orderNumber')}:{' '}
                                        <strong>#{createdOrder.dailyOrderNumber}</strong>
                                    </p>

                                    <p className="mt-1 text-sm text-text-secondary">
                                        {t('cashier.status')}:{' '}
                                        {getOrderStatus(createdOrder.status)}
                                    </p>

                                    <p className="mt-1 text-sm text-text-secondary">
                                        {t('cashier.total')}:{' '}
                                        {formatCurrency(createdOrder.totalAmount)}
                                    </p>
                                </div>
                            )}

                            {/* Payment method selection and confirmation */}
                            {createdOrder && (
                                <div className="space-y-3 rounded-xl border border-white/10 bg-surface p-4">
                                    <h2 className="font-semibold">
                                        {t('cashier.paymentMethod')}
                                    </h2>

                                    {selectedPayment ? (
                                        <div className="rounded-lg bg-green-500/10 p-3">
                                            <p className="font-semibold text-green-500">
                                                {t('cashier.paymentMethodSelected')}
                                            </p>

                                            <p className="mt-1 text-sm text-text-primary">
                                                {t('cashier.method')}:{' '}
                                                {selectedPayment.method === 0
                                                    ? t('cashier.cash')
                                                    : t('cashier.qrPayment')}
                                            </p>

                                            <p className="mt-1 text-sm text-text-secondary">
                                                {t('cashier.paymentStatus')}:{' '}
                                                {getPaymentStatus(selectedPayment.status)}
                                            </p>

                                            <p className="mt-1 text-sm text-text-secondary">
                                                {t('cashier.amount')}:{' '}
                                                {formatCurrency(selectedPayment.amount)}
                                            </p>
                                        </div>
                                    ) : (
                                        <div className="grid grid-cols-2 gap-3">
                                            <button
                                                type="button"
                                                onClick={() => handleSelectPaymentMethod('Cash')}
                                                disabled={isSelectingPaymentMethod}
                                                className="rounded-xl border border-white/10 bg-surface-light p-4 font-semibold transition hover:border-brand-yellow disabled:opacity-50"
                                            >
                                                {t('cashier.cash')}
                                            </button>

                                            <button
                                                type="button"
                                                onClick={() => handleSelectPaymentMethod('QR')}
                                                disabled={isSelectingPaymentMethod}
                                                className="rounded-xl border border-white/10 bg-surface-light p-4 font-semibold transition hover:border-brand-yellow disabled:opacity-50"
                                            >
                                                {t('cashier.qrPayment')}
                                            </button>
                                        </div>
                                    )}

                                    {isSelectingPaymentMethod && (
                                        <p className="text-sm text-text-secondary">
                                            {t('cashier.selectingPayment')}
                                        </p>
                                    )}

                                    {paymentError && (
                                        <p className="text-sm text-red-500">
                                            {paymentError}
                                        </p>
                                    )}

                                    {selectedPayment && !confirmedPayment && (
                                        <button
                                            type="button"
                                            onClick={handleConfirmPayment}
                                            disabled={isConfirmingPayment}
                                            className="w-full rounded-xl bg-brand-yellow p-3 font-bold text-black transition hover:opacity-90 disabled:opacity-50"
                                        >
                                            {isConfirmingPayment
                                                ? t('cashier.confirmingPayment')
                                                : t('cashier.confirmPayment')}
                                        </button>
                                    )}

                                    {confirmedPayment && (
                                        <div className="rounded-lg bg-green-500/10 p-3">
                                            <p className="font-semibold text-green-500">
                                                {t('cashier.paymentConfirmed')}
                                            </p>

                                            <p className="mt-1 text-sm text-text-primary">
                                                {t('cashier.orderStatus')}:{' '}
                                                {getOrderStatus(confirmedPayment.orderStatus)}
                                            </p>

                                            <p className="mt-1 text-sm text-text-secondary">
                                                {t('cashier.paymentStatus')}:{' '}
                                                {t('cashier.paymentSucceeded')}
                                            </p>
                                        </div>
                                    )}

                                    {confirmationError && (
                                        <p className="text-sm text-red-500">
                                            {confirmationError}
                                        </p>
                                    )}
                                </div>
                            )}

                            {/* Submission error */}
                            {submitError && (
                                <div className="rounded-xl border border-red-500/30 bg-red-500/10 p-3 text-sm text-red-500">
                                    {submitError}
                                </div>
                            )}

                            {/* Customer information */}
                            {orderType !== 'DineIn' && (
                                <div className="space-y-3 rounded-xl bg-surface p-4">
                                    <h3 className="text-sm font-semibold">
                                        {t('cashier.customerDetails')}
                                    </h3>

                                    <input
                                        type="text"
                                        value={customerName}
                                        onChange={(event) => setCustomerName(event.target.value)}
                                        placeholder={t('cashier.customerName')}
                                        className="w-full rounded-lg border border-white/10 bg-surface-light px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                    />

                                    <input
                                        type="tel"
                                        value={customerPhone}
                                        onChange={(event) => setCustomerPhone(event.target.value)}
                                        placeholder={t('cashier.customerPhone')}
                                        className="w-full rounded-lg border border-white/10 bg-surface-light px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                    />

                                    {orderType === 'Delivery' && (
                                        <>
                                            <input
                                                type="text"
                                                value={deliveryAddress}
                                                onChange={(event) => setDeliveryAddress(event.target.value)}
                                                placeholder={t('cashier.deliveryAddress')}
                                                className="w-full rounded-lg border border-white/10 bg-surface-light px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                            />

                                            <textarea
                                                value={deliveryInstructions}
                                                onChange={(event) => setDeliveryInstructions(event.target.value)}
                                                placeholder={t('cashier.deliveryInstructions')}
                                                rows={2}
                                                className="w-full resize-none rounded-lg border border-white/10 bg-surface-light px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                            />
                                        </>
                                    )}
                                </div>
                            )}

                            {/* Cart */}
                            <div className="min-w-0">
                                <OrderCart
                                    items={cartItems}
                                    onIncrease={increaseQuantity}
                                    onDecrease={decreaseQuantity}
                                    onRemove={removeFromCart}
                                    onCustomize={openCustomization}
                                    onClear={clearCart}
                                    onContinue={handleCreateOrder}
                                    isSubmitting={isSubmitting}
                                />
                            </div>
                        </div>
                    </div>
                </div>
            </div>

            {/* Product customization modal */}
            {customizingCartItem && (
                <div
                    className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4"
                    onClick={closeCustomization}
                >
                    <div
                        className="w-full max-w-lg rounded-2xl bg-card p-5 shadow-2xl"
                        onClick={(event) => event.stopPropagation()}
                    >
                        {/* Modal header */}
                        <div className="flex items-start justify-between gap-4 border-b border-border pb-4">
                            <div>
                                <h2 className="text-lg font-bold">
                                    {t('cashier.customizeProduct')}
                                </h2>

                                <p className="mt-1 text-sm text-text-secondary">
                                    {customizingCartItem.name}
                                </p>
                            </div>

                            <button
                                type="button"
                                onClick={closeCustomization}
                                className="rounded-lg p-2 text-text-secondary transition hover:bg-surface-light hover:text-text-primary"
                                aria-label={t('common.close')}
                            >
                                <X size={20} />
                            </button>
                        </div>

                        {/* Available options */}
                        <div className="max-h-[55vh] space-y-3 overflow-y-auto py-4">
                            {customizingCartItem.availableOptions.map((option) => {
                                const isSelected = selectedOptionIds.includes(option.id)

                                return (
                                    <label
                                        key={option.id}
                                        className={`flex cursor-pointer items-center justify-between gap-3 rounded-xl border p-4 transition ${
                                            isSelected
                                                ? 'border-brand-yellow bg-brand-yellow/10'
                                                : 'border-border bg-surface hover:bg-surface-light'
                                        }`}
                                    >
                                        <div className="flex min-w-0 items-center gap-3">
                                            <input
                                                type="checkbox"
                                                checked={isSelected}
                                                onChange={() => toggleOption(option.id)}
                                                className="h-5 w-5 accent-yellow-400"
                                            />

                                            <div className="min-w-0">
                                                <p className="font-medium">
                                                    {option.name}
                                                </p>

                                                <p className="mt-1 text-xs text-text-secondary">
                                                    {option.type === 1
                                                        ? t('cashier.removeOption')
                                                        : t('cashier.extraOption')}
                                                </p>
                                            </div>
                                        </div>

                                        <span className="shrink-0 text-sm font-semibold">
                                            {option.additionalPrice > 0
                                                ? `+${formatCurrency(option.additionalPrice)}`
                                                : t('cashier.free')}
                                        </span>
                                    </label>
                                )
                            })}
                        </div>

                        {/* Modal footer */}
                        <div className="border-t border-border pt-4">
                            <div className="mb-4 flex items-center justify-between">
                                <span className="text-sm text-text-secondary">
                                    {t('cashier.itemPrice')}
                                </span>

                                <span className="text-lg font-bold text-brand-yellow">
                                    {formatCurrency(
                                        customizingCartItem.basePrice +
                                        customizingCartItem.availableOptions
                                            .filter((option) =>
                                                selectedOptionIds.includes(option.id) &&
                                                option.type === 2,
                                            )
                                            .reduce(
                                                (total, option) =>
                                                    total + option.additionalPrice,
                                                0,
                                            ),
                                    )}
                                </span>
                            </div>

                            <div className="flex gap-3">
                                <button
                                    type="button"
                                    onClick={closeCustomization}
                                    className="flex-1 rounded-xl border border-border py-3 font-semibold transition hover:bg-surface-light"
                                >
                                    {t('common.cancel')}
                                </button>

                                <button
                                    type="button"
                                    onClick={saveCustomization}
                                    className="flex-1 rounded-xl bg-brand-yellow py-3 font-bold text-black transition hover:brightness-95"
                                >
                                    {t('cashier.saveCustomization')}
                                </button>
                            </div>
                        </div>
                    </div>
                </div>
            )}
        </div>
    )
}

export default CashierPage
