
import { useState, type FormEvent } from 'react'
import {
    AlertCircle,
    CheckCircle2,
    Eye,
    EyeOff,
    KeyRound,
    Loader2,
    LockKeyhole,
    Save,
    Settings2,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import authenticationApi from '../../../services/api/authenticationApi'
import settingsApi from '../../../services/api/settingsApi'
import { useRestaurantSettings } from '../../../app/providers/RestaurantSettingsProvider'

import RestaurantInformation from '../components/RestaurantInformation'
import AppearanceSettings from '../components/AppearanceSettings'
import DashboardWidgets from '../components/DashboardWidgets'

import type { UpdateRestaurantSettingsRequest } from '../types/settings.types'
import { getApiErrorMessage } from '../../../utils/apiError'
import { useNavigate } from 'react-router-dom'
import { useAuth } from '../../../app/providers/AuthProvider'

interface PasswordForm {
    currentPassword: string
    newPassword: string
    confirmNewPassword: string
}

type PasswordField = keyof PasswordForm

interface RestaurantForm {
    restaurantName: string
    phoneNumber: string
    address: string
    primaryColor: string
    accentColor: string
    isClockEnabled: boolean
    isWeatherEnabled: boolean
    weatherLocation: string
    /** Comma-separated non-cash providers shown as buttons at the till. */
    nonCashProviders: string
    payLaterEnabled: boolean
    separateCustomerSales: boolean
}

const initialPasswordForm: PasswordForm = {
    currentPassword: '',
    newPassword: '',
    confirmNewPassword: '',
}

const initialRestaurantForm: RestaurantForm = {
    restaurantName: '',
    phoneNumber: '',
    address: '',
    primaryColor: '#171717',
    accentColor: '#FACC15',
    isClockEnabled: true,
    isWeatherEnabled: false,
    weatherLocation: '',
    nonCashProviders: '',
    payLaterEnabled: false,
    separateCustomerSales: true,
}

function isValidHexColor(value: string): boolean {
    return /^#[0-9A-Fa-f]{6}$/.test(value)
}

export default function SettingsPage() {
    const navigate = useNavigate()
    const { logout } = useAuth()
    const { t } = useTranslation()

    const { settings, refreshSettings } = useRestaurantSettings()

    // Restaurant settings
    const [restaurantForm, setRestaurantForm] = useState<RestaurantForm>(
        initialRestaurantForm,
    )

    const [logoUrl, setLogoUrl] = useState<string | null>(null)
    const [selectedImage, setSelectedImage] = useState<File | null>(null)

    const [isSavingSettings, setIsSavingSettings] = useState(false)
    const [settingsError, setSettingsError] = useState('')
    const [settingsSuccess, setSettingsSuccess] = useState('')

    // Password settings
    const [passwordForm, setPasswordForm] = useState(initialPasswordForm)

    const [visibleFields, setVisibleFields] = useState<
        Record<PasswordField, boolean>
    >({
        currentPassword: false,
        newPassword: false,
        confirmNewPassword: false,
    })

    const [isSubmittingPassword, setIsSubmittingPassword] = useState(false)
    const [passwordSuccess, setPasswordSuccess] = useState('')
    const [passwordError, setPasswordError] = useState('')

    // Fill the form whenever the restaurant settings load or change. Done while rendering,
    // as React recommends for state that follows a prop.
    const [syncedSettings, setSyncedSettings] = useState<typeof settings>(null)

    if (settings && settings !== syncedSettings) {
        setSyncedSettings(settings)
        setRestaurantForm({
            restaurantName: settings.restaurantName,
            phoneNumber: settings.phoneNumber ?? '',
            address: settings.address ?? '',
            primaryColor: settings.primaryColor,
            accentColor: settings.accentColor,
            isClockEnabled: settings.isClockEnabled,
            isWeatherEnabled: settings.isWeatherEnabled,
            weatherLocation: settings.weatherLocation ?? '',
            nonCashProviders: (settings.nonCashProviders ?? []).join(', '),
            payLaterEnabled: settings.payLaterEnabled ?? false,
            separateCustomerSales: settings.separateCustomerSales ?? true,
        })

        setLogoUrl(settings.logoUrl)
    }

    // Restaurant form helpers
    const updateRestaurantField = <K extends keyof RestaurantForm>(
        field: K,
        value: RestaurantForm[K],
    ) => {
        setRestaurantForm(previous => ({
            ...previous,
            [field]: value,
        }))

        setSettingsSuccess('')
        setSettingsError('')
    }

    const handleSaveSettings = async (
        event: FormEvent<HTMLFormElement>,
    ) => {
        event.preventDefault()

        setSettingsError('')
        setSettingsSuccess('')

        if (!restaurantForm.restaurantName.trim()) {
            setSettingsError(
                t('settings.validation.restaurantNameRequired'),
            )
            return
        }

        if (
            !isValidHexColor(restaurantForm.primaryColor) ||
            !isValidHexColor(restaurantForm.accentColor)
        ) {
            setSettingsError(t('settings.validation.invalidColor'))
            return
        }

        if (
            restaurantForm.isWeatherEnabled &&
            !restaurantForm.weatherLocation.trim()
        ) {
            setSettingsError(
                t('settings.validation.weatherLocationRequired'),
            )
            return
        }

        const request: UpdateRestaurantSettingsRequest = {
            ...restaurantForm,
            restaurantName: restaurantForm.restaurantName.trim(),
            phoneNumber: restaurantForm.phoneNumber.trim(),
            address: restaurantForm.address.trim(),
            weatherLocation: restaurantForm.weatherLocation.trim(),
            nonCashProviders: restaurantForm.nonCashProviders,
            image: selectedImage,
        }

        try {
            setIsSavingSettings(true)

            await settingsApi.update(request)

            setSelectedImage(null)
            setSettingsSuccess(t('settings.savedSuccessfully'))

            // Apply the saved settings everywhere. The save already succeeded, so a failed
            // reload here must not be reported as a failed save; the provider retries by itself.
            void refreshSettings().catch(() => undefined)
        } catch (error) {
            setSettingsError(
                getApiErrorMessage(error, t('settings.errors.saveFailed')),
            )
        } finally {
            setIsSavingSettings(false)
        }
    }

    // Password form helpers
    const handlePasswordChange = (
        field: PasswordField,
        value: string,
    ) => {
        setPasswordForm(previous => ({
            ...previous,
            [field]: value,
        }))

        setPasswordSuccess('')
        setPasswordError('')
    }

    const togglePasswordVisibility = (field: PasswordField) => {
        setVisibleFields(previous => ({
            ...previous,
            [field]: !previous[field],
        }))
    }

    const validatePasswordForm = (): string | null => {
        if (
            !passwordForm.currentPassword ||
            !passwordForm.newPassword ||
            !passwordForm.confirmNewPassword
        ) {
            return t('settings.validation.allFieldsRequired')
        }

        if (passwordForm.newPassword === passwordForm.currentPassword) {
            return t('settings.validation.passwordMustBeDifferent')
        }

        if (passwordForm.newPassword !== passwordForm.confirmNewPassword) {
            return t('settings.validation.passwordsDoNotMatch')
        }

        return null
    }

    const handlePasswordSubmit = async (
        event: FormEvent<HTMLFormElement>,
    ) => {
        event.preventDefault()

        setPasswordSuccess('')
        setPasswordError('')

        const validationError = validatePasswordForm()

        if (validationError) {
            setPasswordError(validationError)
            return
        }

        try {
            setIsSubmittingPassword(true)

            await authenticationApi.changePassword({
                currentPassword: passwordForm.currentPassword,
                newPassword: passwordForm.newPassword,
                confirmNewPassword: passwordForm.confirmNewPassword,
            })

            setPasswordForm(initialPasswordForm)

            setVisibleFields({
                currentPassword: false,
                newPassword: false,
                confirmNewPassword: false,
            })

            // Changing the password signs out every session, this one included (the server
            // invalidates the token). Say so and go to the login page instead of failing later.
            logout()
            navigate('/login', {
                replace: true,
                state: { notice: t('settings.signInWithNewPassword') },
            })
        } catch (error) {
            setPasswordError(
                getApiErrorMessage(error, t('settings.passwordChangeFailed')),
            )
        } finally {
            setIsSubmittingPassword(false)
        }
    }

    // Reusable password input
    const renderPasswordField = (
        field: PasswordField,
        label: string,
        placeholder: string,
    ) => (
        <div className="space-y-2">
            <label
                htmlFor={field}
                className="block text-sm font-medium text-foreground"
            >
                {label}
            </label>

            <div className="relative">
                <input
                    id={field}
                    type={visibleFields[field] ? 'text' : 'password'}
                    value={passwordForm[field]}
                    onChange={event =>
                        handlePasswordChange(field, event.target.value)
                    }
                    placeholder={placeholder}
                    autoComplete={
                        field === 'currentPassword'
                            ? 'current-password'
                            : 'new-password'
                    }
                    disabled={isSubmittingPassword}
                    className="w-full rounded-xl border border-border bg-background px-4 py-3 pr-12 text-sm text-foreground outline-none transition placeholder:text-muted-foreground focus:border-primary focus:ring-2 focus:ring-primary/20 disabled:cursor-not-allowed disabled:opacity-60"
                />

                <button
                    type="button"
                    onClick={() => togglePasswordVisibility(field)}
                    disabled={isSubmittingPassword}
                    aria-label={
                        visibleFields[field]
                            ? t('settings.hidePassword')
                            : t('settings.showPassword')
                    }
                    className="absolute right-3 top-1/2 -translate-y-1/2 rounded-md p-1 text-muted-foreground transition hover:text-foreground disabled:opacity-50"
                >
                    {visibleFields[field] ? (
                        <EyeOff size={18} />
                    ) : (
                        <Eye size={18} />
                    )}
                </button>
            </div>
        </div>
    )

    const alertClassName = (type: 'error' | 'success') =>
        type === 'error'
            ? 'border-red-500/20 bg-red-500/10 text-red-500'
            : 'border-green-500/20 bg-green-500/10 text-green-600 dark:text-green-400'

    // Wait until global settings are loaded.
    if (!settings) {
        return (
            <div className="flex min-h-64 items-center justify-center">
                <Loader2 size={28} className="animate-spin" />
            </div>
        )
    }

    return (
        <div className="mx-auto w-full max-w-5xl space-y-8 p-4 sm:p-6 lg:p-8">
            <header>
                <h1 className="text-2xl font-bold text-foreground">
                    {t('settings.title')}
                </h1>

                <p className="mt-1 text-sm text-muted-foreground">
                    {t('settings.subtitle')}
                </p>
            </header>

            {/* Restaurant settings */}
            <form onSubmit={handleSaveSettings} className="space-y-6">
                <div className="flex items-center gap-2">
                    <Settings2 size={20} className="text-primary" />

                    <h2 className="text-lg font-bold text-foreground">
                        {t('settings.restaurantSettings')}
                    </h2>
                </div>

                {settingsError && (
                    <div
                        role="alert"
                        className={`flex items-start gap-3 rounded-xl border p-4 text-sm ${alertClassName('error')}`}
                    >
                        <AlertCircle size={18} className="mt-0.5 shrink-0" />
                        <p>{settingsError}</p>
                    </div>
                )}

                {settingsSuccess && (
                    <div
                        role="status"
                        className={`flex items-start gap-3 rounded-xl border p-4 text-sm ${alertClassName('success')}`}
                    >
                        <CheckCircle2 size={18} className="mt-0.5 shrink-0" />
                        <p>{settingsSuccess}</p>
                    </div>
                )}

                <RestaurantInformation
                    restaurantName={restaurantForm.restaurantName}
                    phoneNumber={restaurantForm.phoneNumber}
                    address={restaurantForm.address}
                    logoUrl={logoUrl}
                    selectedImage={selectedImage}
                    onRestaurantNameChange={value =>
                        updateRestaurantField('restaurantName', value)
                    }
                    onPhoneNumberChange={value =>
                        updateRestaurantField('phoneNumber', value)
                    }
                    onAddressChange={value =>
                        updateRestaurantField('address', value)
                    }
                    onImageChange={setSelectedImage}
                    disabled={isSavingSettings}
                />

                <AppearanceSettings
                    primaryColor={restaurantForm.primaryColor}
                    accentColor={restaurantForm.accentColor}
                    onPrimaryColorChange={value =>
                        updateRestaurantField('primaryColor', value)
                    }
                    onAccentColorChange={value =>
                        updateRestaurantField('accentColor', value)
                    }
                    disabled={isSavingSettings}
                />
                
                <DashboardWidgets
                    isClockEnabled={restaurantForm.isClockEnabled}
                    isWeatherEnabled={restaurantForm.isWeatherEnabled}
                    weatherLocation={restaurantForm.weatherLocation}
                    onClockEnabledChange={value =>
                        updateRestaurantField('isClockEnabled', value)
                    }
                    onWeatherEnabledChange={value =>
                        updateRestaurantField('isWeatherEnabled', value)
                    }
                    onWeatherLocationChange={value =>
                        updateRestaurantField('weatherLocation', value)
                    }
                    disabled={isSavingSettings}
                />

                {/* Non-cash payment providers shown as buttons at the till */}
                <section className="rounded-2xl border border-border bg-card p-5 sm:p-6">
                    <h3 className="text-base font-semibold text-foreground">
                        {t('settings.paymentProviders')}
                    </h3>
                    <p className="mt-1 text-sm text-muted-foreground">
                        {t('settings.paymentProvidersHint')}
                    </p>
                    <input
                        type="text"
                        value={restaurantForm.nonCashProviders}
                        onChange={event => updateRestaurantField('nonCashProviders', event.target.value)}
                        maxLength={500}
                        disabled={isSavingSettings}
                        placeholder="Alif, DC, Eskhata"
                        aria-label={t('settings.paymentProviders')}
                        className="mt-3 w-full rounded-xl border border-border bg-background px-4 py-3 text-sm text-foreground outline-none transition focus:border-primary focus:ring-2 focus:ring-primary/20 disabled:opacity-60"
                    />
                </section>

                {/* Regular customers: pay later and separate reporting */}
                <section className="rounded-2xl border border-border bg-card p-5 sm:p-6">
                    <h3 className="text-base font-semibold text-foreground">
                        {t('settings.customerAccounts')}
                    </h3>
                    <p className="mt-1 text-sm text-muted-foreground">
                        {t('settings.customerAccountsHint')}
                    </p>
                    {([
                        ['payLaterEnabled', 'settings.payLaterEnabled', 'settings.payLaterEnabledHint'],
                        ['separateCustomerSales', 'settings.separateCustomerSales', 'settings.separateCustomerSalesHint'],
                    ] as const).map(([field, label, hint]) => (
                        <label key={field} className="mt-4 flex cursor-pointer items-start gap-3">
                            <input
                                type="checkbox"
                                checked={restaurantForm[field]}
                                onChange={event => updateRestaurantField(field, event.target.checked)}
                                disabled={isSavingSettings}
                                className="mt-1 h-4 w-4 accent-primary"
                            />
                            <span>
                                <span className="block text-sm font-medium text-foreground">{t(label)}</span>
                                <span className="block text-xs text-muted-foreground">{t(hint)}</span>
                            </span>
                        </label>
                    ))}
                </section>

                <div className="flex justify-end border-t border-border pt-5">
                    <button
                        type="submit"
                        disabled={isSavingSettings}
                        className="inline-flex items-center justify-center gap-2 rounded-xl bg-primary px-5 py-3 text-sm font-semibold text-primary-foreground transition hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-60"
                    >
                        {isSavingSettings ? (
                            <>
                                <Loader2 size={17} className="animate-spin" />
                                {t('settings.saving')}
                            </>
                        ) : (
                            <>
                                <Save size={17} />
                                {t('settings.saveSettings')}
                            </>
                        )}
                    </button>
                </div>
            </form>

            {/* Change password */}
            <section className="overflow-hidden rounded-2xl border border-border bg-card">
                <div className="flex items-center gap-3 border-b border-border p-5 sm:p-6">
                    <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-primary/10 text-primary">
                        <KeyRound size={21} />
                    </div>

                    <div>
                        <h2 className="font-semibold text-foreground">
                            {t('settings.changePassword')}
                        </h2>

                        <p className="mt-1 text-sm text-muted-foreground">
                            {t('settings.changePasswordDescription')}
                        </p>
                    </div>
                </div>

                <form
                    onSubmit={handlePasswordSubmit}
                    className="space-y-5 p-5 sm:p-6"
                >
                    {renderPasswordField(
                        'currentPassword',
                        t('settings.currentPassword'),
                        t('settings.currentPasswordPlaceholder'),
                    )}

                    <div className="border-t border-border" />

                    {renderPasswordField(
                        'newPassword',
                        t('settings.newPassword'),
                        t('settings.newPasswordPlaceholder'),
                    )}

                    {renderPasswordField(
                        'confirmNewPassword',
                        t('settings.confirmNewPassword'),
                        t('settings.confirmNewPasswordPlaceholder'),
                    )}

                    {passwordError && (
                        <div
                            role="alert"
                            className={`flex items-start gap-3 rounded-xl border p-4 text-sm ${alertClassName('error')}`}
                        >
                            <AlertCircle size={18} className="mt-0.5 shrink-0" />
                            <p>{passwordError}</p>
                        </div>
                    )}

                    {passwordSuccess && (
                        <div
                            role="status"
                            className={`flex items-start gap-3 rounded-xl border p-4 text-sm ${alertClassName('success')}`}
                        >
                            <CheckCircle2 size={18} className="mt-0.5 shrink-0" />
                            <p>{passwordSuccess}</p>
                        </div>
                    )}

                    <div className="flex justify-end border-t border-border pt-5">
                        <button
                            type="submit"
                            disabled={isSubmittingPassword}
                            className="inline-flex items-center justify-center gap-2 rounded-xl bg-primary px-5 py-3 text-sm font-semibold text-primary-foreground transition hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-60"
                        >
                            {isSubmittingPassword ? (
                                <>
                                    <Loader2 size={17} className="animate-spin" />
                                    {t('settings.changingPassword')}
                                </>
                            ) : (
                                <>
                                    <LockKeyhole size={17} />
                                    {t('settings.updatePassword')}
                                </>
                            )}
                        </button>
                    </div>
                </form>
            </section>
        </div>
    )
}
