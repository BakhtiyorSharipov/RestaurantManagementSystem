
import { useTranslation } from 'react-i18next'
import { Clock3, CloudSun, MapPin } from 'lucide-react'

interface DashboardWidgetsProps {
    isClockEnabled: boolean
    isWeatherEnabled: boolean
    weatherLocation: string
    onClockEnabledChange: (value: boolean) => void
    onWeatherEnabledChange: (value: boolean) => void
    onWeatherLocationChange: (value: string) => void
    disabled?: boolean
}

export default function DashboardWidgets({
                                             isClockEnabled,
                                             isWeatherEnabled,
                                             weatherLocation,
                                             onClockEnabledChange,
                                             onWeatherEnabledChange,
                                             onWeatherLocationChange,
                                             disabled = false,
                                         }: DashboardWidgetsProps) {
    const { t } = useTranslation()

    const toggleClassName = (enabled: boolean) =>
        `relative inline-flex h-6 w-11 shrink-0 items-center rounded-full transition-colors ${
            enabled ? 'bg-primary' : 'bg-muted'
        }`

    const toggleDotClassName = (enabled: boolean) =>
        `inline-block h-4 w-4 transform rounded-full bg-white transition-transform ${
            enabled ? 'translate-x-6' : 'translate-x-1'
        }`

    return (
        <section className="overflow-hidden rounded-2xl border border-border bg-card">
            <div className="flex items-center gap-3 border-b border-border p-5 sm:p-6">
                <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-primary/10 text-primary">
                    <CloudSun size={21} />
                </div>

                <div>
                    <h2 className="font-semibold text-foreground">
                        {t('settings.widgets.title')}
                    </h2>
                    <p className="mt-1 text-sm text-muted-foreground">
                        {t('settings.widgets.description')}
                    </p>
                </div>
            </div>

            <div className="divide-y divide-border">
                <div className="flex items-center justify-between gap-4 p-5 sm:p-6">
                    <div className="flex items-center gap-3">
                        <div className="flex h-10 w-10 items-center justify-center rounded-xl bg-muted text-muted-foreground">
                            <Clock3 size={20} />
                        </div>

                        <div>
                            <p className="text-sm font-semibold text-foreground">
                                {t('settings.widgets.clock')}
                            </p>
                            <p className="mt-1 text-xs text-muted-foreground">
                                {t('settings.widgets.clockDescription')}
                            </p>
                        </div>
                    </div>

                    <button
                        type="button"
                        role="switch"
                        aria-checked={isClockEnabled}
                        aria-label={t('settings.widgets.clock')}
                        onClick={() => onClockEnabledChange(!isClockEnabled)}
                        disabled={disabled}
                        className={toggleClassName(isClockEnabled)}
                    >
                        <span className={toggleDotClassName(isClockEnabled)} />
                    </button>
                </div>

                <div className="space-y-5 p-5 sm:p-6">
                    <div className="flex items-center justify-between gap-4">
                        <div className="flex items-center gap-3">
                            <div className="flex h-10 w-10 items-center justify-center rounded-xl bg-muted text-muted-foreground">
                                <CloudSun size={20} />
                            </div>

                            <div>
                                <p className="text-sm font-semibold text-foreground">
                                    {t('settings.widgets.weather')}
                                </p>
                                <p className="mt-1 text-xs text-muted-foreground">
                                    {t('settings.widgets.weatherDescription')}
                                </p>
                            </div>
                        </div>

                        <button
                            type="button"
                            role="switch"
                            aria-checked={isWeatherEnabled}
                            aria-label={t('settings.widgets.weather')}
                            onClick={() => onWeatherEnabledChange(!isWeatherEnabled)}
                            disabled={disabled}
                            className={toggleClassName(isWeatherEnabled)}
                        >
                            <span className={toggleDotClassName(isWeatherEnabled)} />
                        </button>
                    </div>

                    {isWeatherEnabled && (
                        <div className="space-y-2">
                            <label
                                htmlFor="weather-location"
                                className="flex items-center gap-2 text-sm font-medium text-foreground"
                            >
                                <MapPin size={16} />
                                {t('settings.widgets.weatherLocation')}
                            </label>

                            <input
                                id="weather-location"
                                type="text"
                                value={weatherLocation}
                                onChange={(event) => onWeatherLocationChange(event.target.value)}
                                placeholder={t('settings.widgets.weatherLocationPlaceholder')}
                                maxLength={150}
                                disabled={disabled}
                                className="w-full rounded-xl border border-border bg-background px-4 py-3 text-sm text-foreground outline-none transition placeholder:text-muted-foreground focus:border-primary focus:ring-2 focus:ring-primary/20 disabled:opacity-60"
                            />

                            <p className="text-xs text-muted-foreground">
                                {t('settings.widgets.weatherLocationHint')}
                            </p>
                        </div>
                    )}

                    <div className="flex items-start gap-3 rounded-xl border border-border bg-background p-4">
                        <CloudSun size={20} className="mt-0.5 shrink-0 text-primary" />
                        <div>
                            <p className="text-sm font-semibold text-foreground">
                                {t('settings.widgets.weatherEffectsTitle')}
                            </p>
                            <p className="mt-1 text-xs leading-relaxed text-muted-foreground">
                                {t('settings.widgets.weatherEffectsDescription')}
                            </p>
                        </div>
                    </div>
                </div>
            </div>
        </section>
    )
}
