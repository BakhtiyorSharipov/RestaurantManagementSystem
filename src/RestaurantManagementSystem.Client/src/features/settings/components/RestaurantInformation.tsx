
import { useEffect, useMemo, useState, type ChangeEvent } from 'react'
import { ImagePlus, Store, Upload, X } from 'lucide-react'
import { useTranslation } from 'react-i18next'

interface RestaurantInformationProps {
    restaurantName: string
    phoneNumber: string
    address: string
    logoUrl: string | null
    selectedImage: File | null
    onRestaurantNameChange: (value: string) => void
    onPhoneNumberChange: (value: string) => void
    onAddressChange: (value: string) => void
    onImageChange: (file: File | null) => void
    disabled?: boolean
}

export default function RestaurantInformation({
                                                  restaurantName,
                                                  phoneNumber,
                                                  address,
                                                  logoUrl,
                                                  selectedImage,
                                                  onRestaurantNameChange,
                                                  onPhoneNumberChange,
                                                  onAddressChange,
                                                  onImageChange,
                                                  disabled = false,
                                              }: RestaurantInformationProps) {
    const { t } = useTranslation()
    const [imageError, setImageError] = useState('')
    const previewUrl = useMemo(
        () => (selectedImage ? URL.createObjectURL(selectedImage) : null),
        [selectedImage],
    )

    // Release the temporary preview URL when the image changes or the form closes.
    useEffect(() => {
        return () => {
            if (previewUrl) {
                URL.revokeObjectURL(previewUrl)
            }
        }
    }, [previewUrl])

    const handleImageChange = (event: ChangeEvent<HTMLInputElement>) => {
        const file = event.target.files?.[0] ?? null
        if (!file) return

        const allowedTypes = ['image/jpeg', 'image/png', 'image/webp']

        // Say why a file is refused instead of ignoring it.
        if (!allowedTypes.includes(file.type)) {
            setImageError(t('products.validation.imageType'))
            event.target.value = ''
            return
        }

        if (file.size > 5 * 1024 * 1024) {
            setImageError(t('products.validation.imageSize'))
            event.target.value = ''
            return
        }

        setImageError('')
        onImageChange(file)
        event.target.value = ''
    }

    const displayedLogo = previewUrl ?? logoUrl

    const inputClassName =
        'w-full rounded-xl border border-border bg-background px-4 py-3 text-sm text-foreground outline-none transition placeholder:text-muted-foreground focus:border-primary focus:ring-2 focus:ring-primary/20 disabled:opacity-60'

    return (
        <section className="overflow-hidden rounded-2xl border border-border bg-card">
            <div className="flex items-center gap-3 border-b border-border p-5 sm:p-6">
                <div className="flex h-11 w-11 items-center justify-center rounded-xl bg-primary/10 text-primary">
                    <Store size={21} />
                </div>

                <div>
                    <h2 className="font-semibold text-foreground">
                        {t('settings.restaurantInformation.title')}
                    </h2>
                    <p className="mt-1 text-sm text-muted-foreground">
                        {t('settings.restaurantInformation.description')}
                    </p>
                </div>
            </div>

            <div className="space-y-6 p-5 sm:p-6">
                <div className="flex flex-col gap-4 sm:flex-row sm:items-center">
                    <div className="flex h-24 w-24 shrink-0 items-center justify-center overflow-hidden rounded-2xl border border-border bg-background">
                        {displayedLogo ? (
                            <img
                                src={displayedLogo}
                                alt={t('settings.restaurantInformation.logoAlt')}
                                className="h-full w-full object-contain"
                            />
                        ) : (
                            <ImagePlus size={32} className="text-muted-foreground" />
                        )}
                    </div>

                    <div className="space-y-2">
                        <p className="text-sm font-semibold text-foreground">
                            {t('settings.restaurantInformation.logo')}
                        </p>

                        <p className="text-xs text-muted-foreground">
                            {t('settings.restaurantInformation.logoHint')}
                        </p>

                        <div className="flex flex-wrap gap-2">
                            <label className={`inline-flex cursor-pointer items-center gap-2 rounded-xl border border-border px-4 py-2.5 text-sm font-medium transition hover:bg-muted ${disabled ? 'pointer-events-none opacity-60' : ''}`}>
                                <Upload size={16} />
                                {t('settings.restaurantInformation.uploadLogo')}
                                <input
                                    type="file"
                                    accept="image/jpeg,image/png,image/webp"
                                    onChange={handleImageChange}
                                    disabled={disabled}
                                    className="hidden"
                                />
                            </label>

                            {imageError && (
                                <p role="alert" className="text-sm text-red-500">
                                    {imageError}
                                </p>
                            )}

                            {selectedImage && (
                                <button
                                    type="button"
                                    onClick={() => onImageChange(null)}
                                    disabled={disabled}
                                    className="inline-flex items-center gap-2 rounded-xl border border-border px-4 py-2.5 text-sm font-medium text-muted-foreground transition hover:bg-muted disabled:opacity-60"
                                >
                                    <X size={16} />
                                    {t('common.cancel')}
                                </button>
                            )}
                        </div>
                    </div>
                </div>

                <div className="grid grid-cols-1 gap-5 sm:grid-cols-2">
                    <div className="space-y-2 sm:col-span-2">
                        <label className="text-sm font-medium text-foreground">
                            {t('settings.restaurantInformation.name')}
                        </label>
                        <input
                            value={restaurantName}
                            onChange={(event) => onRestaurantNameChange(event.target.value)}
                            placeholder={t('settings.restaurantInformation.namePlaceholder')}
                            maxLength={150}
                            disabled={disabled}
                            className={inputClassName}
                        />
                    </div>

                    <div className="space-y-2">
                        <label className="text-sm font-medium text-foreground">
                            {t('settings.restaurantInformation.phone')}
                        </label>
                        <input
                            value={phoneNumber}
                            onChange={(event) => onPhoneNumberChange(event.target.value)}
                            placeholder={t('settings.restaurantInformation.phonePlaceholder')}
                            maxLength={30}
                            disabled={disabled}
                            className={inputClassName}
                        />
                    </div>

                    <div className="space-y-2">
                        <label className="text-sm font-medium text-foreground">
                            {t('settings.restaurantInformation.address')}
                        </label>
                        <input
                            value={address}
                            onChange={(event) => onAddressChange(event.target.value)}
                            placeholder={t('settings.restaurantInformation.addressPlaceholder')}
                            maxLength={300}
                            disabled={disabled}
                            className={inputClassName}
                        />
                    </div>
                </div>
            </div>
        </section>
    )
}
