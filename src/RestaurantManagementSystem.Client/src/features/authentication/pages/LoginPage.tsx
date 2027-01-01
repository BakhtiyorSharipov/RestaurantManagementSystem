
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import {
    Eye,
    EyeOff,
    LockKeyhole,
    UserRound,
    Utensils,
    Sun,
    Moon,
} from 'lucide-react'
import { useLocation, useNavigate } from 'react-router-dom'
import axios from 'axios'

import { useAuth } from '../../../app/providers/AuthProvider'
import { useTheme } from '../../../app/providers/ThemeProvider'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'
import { getImageUrl } from '../../../utils/imageUtils'
import { getDefaultRoute } from '../utils/employeeRole.utils'
import { getApiErrorMessage } from '../../../utils/apiError'

function LoginPage() {
    const { login } = useAuth()
    const { t, i18n } = useTranslation()
    const { theme, toggleTheme } = useTheme()
    const { settings } = useRestaurantSettings()
    // Each restaurant sets its own name and logo in Settings; nothing is hard-coded.
    const restaurantName = settings?.restaurantName ?? ''
    const logoUrl = getImageUrl(settings?.logoUrl)
    const navigate = useNavigate()
    // Set by pages that sign the user out on purpose, e.g. after a password change.
    const notice = (useLocation().state as { notice?: string } | null)?.notice

    const [username, setUsername] = useState('')
    const [password, setPassword] = useState('')
    const [showPassword, setShowPassword] = useState(false)
    const [isSubmitting, setIsSubmitting] = useState(false)
    const [error, setError] = useState('')

    const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault()
        setError('')

        if (!username.trim()) {
            setError(t('auth.usernameRequired'))
            return
        }

        if (username.trim().length > 100) {
            setError(t('auth.usernameMaxLength'))
            return
        }

        if (!password) {
            setError(t('auth.passwordRequired'))
            return
        }

        try {
            setIsSubmitting(true)

            const employee = await login({
                username: username.trim(),
                password,
            })

            navigate(getDefaultRoute(employee.role), {
                replace: true,
            })
        } catch (loginError) {
            // A wrong password is 401; anything else (offline, server down, too many tries) says so.
            setError(
                axios.isAxiosError(loginError) && loginError.response?.status === 401
                    ? t('auth.invalidCredentials')
                    : getApiErrorMessage(loginError, t('auth.invalidCredentials')),
            )
        } finally {
            setIsSubmitting(false)
        }
    }

    return (
        <main className="relative flex min-h-screen items-center justify-center bg-background px-4 py-8 text-text-primary">

            {/* Theme switcher */}
            <button
                type="button"
                onClick={toggleTheme}
                className="absolute right-5 top-5 rounded-lg border border-black/10 bg-surface p-3 transition hover:bg-surface-light"
                aria-label={t('common.toggleTheme')}
            >
                {theme === 'dark' ? <Sun size={20} /> : <Moon size={20} />}
            </button>

            <div className="w-full max-w-md">

                {/* Brand */}
                <div className="mb-8 flex flex-col items-center">
                    {logoUrl ? (
                        <img
                            src={logoUrl}
                            alt={restaurantName}
                            className="mb-4 h-16 w-16 rounded-2xl object-cover"
                        />
                    ) : (
                        <div className="mb-4 flex h-16 w-16 items-center justify-center rounded-2xl bg-brand-yellow text-black">
                            <Utensils size={32} />
                        </div>
                    )}

                    <h1 className="min-h-9 text-center text-3xl font-black tracking-tight text-brand-yellow">
                        {restaurantName}
                    </h1>

                    <p className="mt-2 text-sm text-text-secondary">
                        {t('app.description')}
                    </p>
                </div>

                {/* Login card */}
                <div className="rounded-2xl border border-black/10 bg-surface p-6 shadow-2xl sm:p-8">

                    <div className="mb-7">
                        <h2 className="text-2xl font-bold">
                            {t('auth.welcome')}
                        </h2>

                        <p className="mt-2 text-sm text-text-secondary">
                            {t('auth.loginDescription')}
                        </p>
                    </div>

                    {notice && !error && (
                        <div
                            role="status"
                            className="mb-5 rounded-lg border border-emerald-500/30 bg-emerald-500/10 px-4 py-3 text-sm text-emerald-500"
                        >
                            {notice}
                        </div>
                    )}

                    <form onSubmit={handleSubmit} className="space-y-5">

                        {/* Username */}
                        <div>
                            <label
                                htmlFor="username"
                                className="mb-2 block text-sm font-medium"
                            >
                                {t('auth.username')}
                            </label>

                            <div className="relative">
                                <UserRound
                                    size={18}
                                    className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary"
                                />

                                <input
                                    id="username"
                                    type="text"
                                    value={username}
                                    onChange={(event) => setUsername(event.target.value)}
                                    maxLength={100}
                                    autoComplete="username"
                                    placeholder={t('auth.usernamePlaceholder')}
                                    className="w-full rounded-lg border border-black/10 bg-surface-light py-3 pl-10 pr-4 text-sm outline-none transition focus:border-brand-yellow"
                                />
                            </div>
                        </div>

                        {/* Password */}
                        <div>
                            <label
                                htmlFor="password"
                                className="mb-2 block text-sm font-medium"
                            >
                                {t('auth.password')}
                            </label>

                            <div className="relative">
                                <LockKeyhole
                                    size={18}
                                    className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary"
                                />

                                <input
                                    id="password"
                                    type={showPassword ? 'text' : 'password'}
                                    value={password}
                                    onChange={(event) => setPassword(event.target.value)}
                                    autoComplete="current-password"
                                    placeholder={t('auth.passwordPlaceholder')}
                                    className="w-full rounded-lg border border-black/10 bg-surface-light py-3 pl-10 pr-12 text-sm outline-none transition focus:border-brand-yellow"
                                />

                                <button
                                    type="button"
                                    onClick={() => setShowPassword(!showPassword)}
                                    className="absolute right-3 top-1/2 -translate-y-1/2 text-text-secondary hover:text-text-primary"
                                    aria-label={showPassword ? 'Hide password' : 'Show password'}
                                >
                                    {showPassword ? (
                                        <EyeOff size={18} />
                                    ) : (
                                        <Eye size={18} />
                                    )}
                                </button>
                            </div>
                        </div>

                        {/* Error */}
                        {error && (
                            <div
                                role="alert"
                                className="rounded-lg border border-red-900 bg-red-950/40 px-4 py-3 text-sm text-red-400"
                            >
                                {error}
                            </div>
                        )}

                        {/* Submit */}
                        <button
                            type="submit"
                            disabled={isSubmitting}
                            className="flex w-full items-center justify-center rounded-lg bg-brand-yellow px-4 py-3 font-bold text-black transition hover:bg-yellow-400 disabled:cursor-not-allowed disabled:opacity-60"
                        >
                            {isSubmitting ? t('common.loading') : t('auth.login')}
                        </button>

                    </form>

                    {/* Language selector */}
                    <div className="mt-7 flex items-center justify-center gap-3 border-t border-black/10 pt-5">
                        {(['tg', 'ru', 'en'] as const).map((language) => (
                            <button
                                key={language}
                                type="button"
                                onClick={() => i18n.changeLanguage(language)}
                                className={`rounded-md px-3 py-2 text-sm font-medium transition ${
                                    i18n.language === language
                                        ? 'bg-brand-yellow text-black'
                                        : 'text-text-secondary hover:bg-surface-light hover:text-text-primary'
                                }`}
                            >
                                {language === 'tg'
                                    ? 'Тоҷикӣ'
                                    : language === 'ru'
                                        ? 'Русский'
                                        : 'English'}
                            </button>
                        ))}
                    </div>

                </div>

                {/* Footer */}
                <p className="mt-6 text-center text-xs text-text-secondary">
                    {restaurantName && `${restaurantName} © `}{new Date().getFullYear()}
                </p>

            </div>
        </main>
    )
}

export default LoginPage
