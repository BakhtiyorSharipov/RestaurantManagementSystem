
import { Palette, RotateCcw } from 'lucide-react'
import { useTranslation } from 'react-i18next'

interface AppearanceSettingsProps {
    primaryColor: string
    accentColor: string
    onPrimaryColorChange: (value: string) => void
    onAccentColorChange: (value: string) => void
    disabled?: boolean
}

const defaultColors = {
    primaryColor: '#171717',
    accentColor: '#FACC15',
}

export default function AppearanceSettings({
                                               primaryColor,
                                               accentColor,
                                               onPrimaryColorChange,
                                               onAccentColorChange,
                                               disabled = false,
                                           }: AppearanceSettingsProps) {
    const { t } = useTranslation()

    const colors = [
        {
            key: 'primary',
            label: t('settings.appearance.primaryColor'),
            description: t('settings.appearance.primaryColorDescription'),
            value: primaryColor,
            onChange: onPrimaryColorChange,
        },
        {
            key: 'accent',
            label: t('settings.appearance.accentColor'),
            description: t('settings.appearance.accentColorDescription'),
            value: accentColor,
            onChange: onAccentColorChange,
        },
    ]

    const handleReset = () => {
        onPrimaryColorChange(defaultColors.primaryColor)
        onAccentColorChange(defaultColors.accentColor)
    }

    return (
        <section className="overflow-hidden rounded-2xl border border-border bg-card">
            <div className="flex items-center justify-between gap-3 border-b border-border p-5 sm:p-6">
                <div className="flex items-center gap-3">
                    <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-primary/10 text-primary">
                        <Palette size={21} />
                    </div>

                    <div>
                        <h2 className="font-semibold text-foreground">
                            {t('settings.appearance.title')}
                        </h2>
                        <p className="mt-1 text-sm text-muted-foreground">
                            {t('settings.appearance.description')}
                        </p>
                    </div>
                </div>

                <button
                    type="button"
                    onClick={handleReset}
                    disabled={disabled}
                    className="inline-flex shrink-0 items-center gap-2 rounded-xl border border-border px-3 py-2 text-sm font-medium text-muted-foreground transition hover:bg-muted disabled:opacity-50"
                >
                    <RotateCcw size={15} />
                    {t('settings.appearance.reset')}
                </button>
            </div>

            <div className="grid grid-cols-1 gap-5 p-5 sm:grid-cols-2 sm:p-6">
                {colors.map((color) => (
                    <div key={color.key} className="space-y-3">
                        <div>
                            <p className="text-sm font-semibold text-foreground">
                                {color.label}
                            </p>
                            <p className="mt-1 text-xs text-muted-foreground">
                                {color.description}
                            </p>
                        </div>

                        <div className="flex items-center gap-3 rounded-xl border border-border bg-background p-3">
                            <input
                                type="color"
                                value={color.value}
                                onChange={(event) =>
                                    color.onChange(event.target.value.toUpperCase())
                                }
                                disabled={disabled}
                                className="h-10 w-12 cursor-pointer rounded-lg border-0 bg-transparent disabled:cursor-not-allowed"
                            />

                            <input
                                type="text"
                                value={color.value}
                                onChange={(event) =>
                                    color.onChange(event.target.value.toUpperCase())
                                }
                                maxLength={7}
                                disabled={disabled}
                                className="w-full min-w-0 bg-transparent text-sm font-semibold uppercase outline-none disabled:opacity-60"
                            />
                        </div>
                    </div>
                ))}
            </div>

            <div className="border-t border-border p-5 sm:p-6">
                <p className="mb-3 text-sm font-semibold text-foreground">
                    {t('settings.appearance.preview')}
                </p>

                <div className="flex flex-wrap items-center gap-3 rounded-xl border border-border bg-background p-4">
                    <div
                        className="rounded-lg px-4 py-2 text-sm font-semibold"
                        style={{
                            backgroundColor: primaryColor,
                            color: '#FFFFFF',
                        }}
                    >
                        {t('settings.appearance.primaryPreview')}
                    </div>

                    <div
                        className="rounded-lg px-4 py-2 text-sm font-semibold"
                        style={{
                            backgroundColor: accentColor,
                            color: '#171717',
                        }}
                    >
                        {t('settings.appearance.accentPreview')}
                    </div>
                </div>
            </div>
        </section>
    )
}
