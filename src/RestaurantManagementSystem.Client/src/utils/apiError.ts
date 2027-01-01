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

    return validation || data?.message || data?.title || fallback
}

/** True when the request never reached the server or the server is down. */
export function isConnectionProblem(error: unknown): boolean {
    return axios.isAxiosError(error) &&
        (!error.response || error.response.status >= 500)
}
