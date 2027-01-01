import axios from 'axios'

import i18n from '../i18n'

interface ApiErrorBody {
    code?: string
    message?: string
    title?: string
    errors?: Record<string, string[]> | null
}

/**
 * Turns an API failure into the message a user can act on: the field that failed validation,
 * a concurrent edit, a dropped connection or a server fault, instead of one generic text.
 * `fallback` is used when the server gave no reason.
 */
export function getApiErrorMessage(error: unknown, fallback: string): string {
    if (!axios.isAxiosError(error)) {
        return fallback
    }

    // No response: Wi-Fi dropped, or the server is restarting.
    if (!error.response) {
        return i18n.t('errors.network')
    }

    const status = error.response.status
    const data = typeof error.response.data === 'object' && error.response.data !== null
        ? error.response.data as ApiErrorBody
        : undefined

    if (status === 429) {
        return i18n.t('errors.tooManyAttempts')
    }

    if (data?.code === 'CONCURRENCY_CONFLICT') {
        return i18n.t('errors.concurrency')
    }

    if (status >= 500) {
        return i18n.t('errors.server')
    }

    const validation = data?.errors
        ? Object.values(data.errors).flat().find(Boolean)
        : undefined

    const serverText = validation || data?.message || data?.title

    // The API answers in English. Known messages and codes are translated; any other server
    // text is shown only in English mode, and other languages get the page's own message.
    const known = serverText ? KNOWN_MESSAGES[serverText] : undefined

    if (known) {
        return i18n.t(known)
    }

    if (data?.code && KNOWN_CODES[data.code]) {
        return i18n.t(KNOWN_CODES[data.code])
    }

    if (serverText && i18n.language === 'en') {
        return serverText
    }

    return fallback || serverText || i18n.t('errors.server')
}

const KNOWN_MESSAGES: Record<string, string> = {
    'A reason is required to cancel a paid order.': 'orderDetails.cancellationReasonRequired',
    'The order was paid in the meantime and was not cancelled.': 'errors.paidMeanwhile',
    'Current password is incorrect.': 'errors.currentPasswordWrong',
    'Image size cannot exceed 5 MB.': 'products.validation.imageSize',
    'Only JPEG, PNG, and WebP images are allowed.': 'products.validation.imageType',
    'The uploaded file is not a valid JPEG, PNG, or WebP image.': 'products.validation.imageType',
    'Username already exists.': 'errors.usernameExists',
    'One or more products do not exist or are not on the menu.': 'errors.productUnavailable',
    'Order not found.': 'errors.orderNotFound',
}

const KNOWN_CODES: Record<string, string> = {
    DUPLICATE: 'errors.duplicate',
    FORBIDDEN: 'errors.forbidden',
    RESOURCE_NOT_FOUND: 'errors.notFound',
}

/** True when the request never reached the server or the server is down. */
export function isConnectionProblem(error: unknown): boolean {
    return axios.isAxiosError(error) &&
        (!error.response || error.response.status >= 500)
}
