
import axios from 'axios'

export const API_BASE_URL = '/api/v1'

export const AUTH_SESSION_EXPIRED_EVENT = 'auth:session-expired'

export const UPLOAD_TIMEOUT_MS = 120000

const apiClient = axios.create({
    baseURL: API_BASE_URL,
    // On a Wi-Fi dead spot a request would otherwise hang for minutes with no way to retry.
    // Image uploads get more time where they are sent.
    timeout: 15000,
})

apiClient.interceptors.request.use((config) => {
    const accessToken = sessionStorage.getItem('accessToken')

    if (accessToken) {
        config.headers.Authorization = `Bearer ${accessToken}`
    }

    return config
})

apiClient.interceptors.response.use(
    (response) => response,
    (error) => {
        const status = error.response?.status
        const requestUrl = error.config?.url ?? ''

        const isLoginRequest = requestUrl.includes('/authentication/login')

        if (status === 401 && !isLoginRequest) {
            sessionStorage.removeItem('accessToken')

            window.dispatchEvent(
                new Event(AUTH_SESSION_EXPIRED_EVENT),
            )
        }

        return Promise.reject(error)
    },
)

export default apiClient
