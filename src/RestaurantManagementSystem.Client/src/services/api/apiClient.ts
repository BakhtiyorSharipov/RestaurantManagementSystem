
import axios from 'axios'

export const API_BASE_URL = 'http://localhost:5031/api/v1'

export const AUTH_SESSION_EXPIRED_EVENT = 'auth:session-expired'

const apiClient = axios.create({
    baseURL: API_BASE_URL,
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
