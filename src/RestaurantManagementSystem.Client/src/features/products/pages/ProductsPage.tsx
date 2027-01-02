
import {
    useCallback,
    useEffect,
    useMemo,
    useState,
} from 'react'
import type { FormEvent } from 'react'

import {
    Search,
    RefreshCw,
    Plus,
    Pencil,
    Power,
    X,
    Package,
    ChefHat,
    ChevronLeft,
    ChevronRight,
    AlertCircle,
    Loader2,
    ImagePlus,
    Trash2,
    Layers,
} from 'lucide-react'

import { useTranslation } from 'react-i18next'

import productApi from '../../../services/api/productApi'
import categoryApi from '../../../services/api/categoryApi'
import { getImageUrl } from '../../../utils/imageUtils'

import type { CategoryDto } from '../../categories/types/category.types'

import { ProductOptionType } from '../types/product.types'

import type {
    ProductDto,
    ProductListDto,
    CreateProductRequest,
    UpdateProductRequest,
    ProductOptionRequest,
} from '../types/product.types'
import { getApiErrorMessage as getErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useDebouncedValue } from '../../../hooks/useDebouncedValue'
import { useLatestRequest } from '../../../hooks/useLatestRequest'
import ComboEditor from '../components/ComboEditor'
import { SALES_UNITS, SalesUnit, isWholeUnit, unitLabel } from '../../../utils/units'

const PAGE_SIZE = 10
const MAX_IMAGE_SIZE = 5 * 1024 * 1024

const ALLOWED_IMAGE_TYPES = [
    'image/jpeg',
    'image/png',
    'image/webp',
]

type StatusFilter = 'all' | 'active' | 'inactive'
type KitchenFilter = 'all' | 'yes' | 'no'

interface ProductFormState {
    categoryId: string
    name: string
    price: string
    unitCost: string
    sendToKitchen: boolean
    unit: number
    quickAmounts: string
}

interface ProductOptionFormState {
    name: string
    type: ProductOptionType
    additionalPrice: string
}

const EMPTY_FORM: ProductFormState = {
    categoryId: '',
    name: '',
    price: '',
    unitCost: '',
    sendToKitchen: true,
    unit: SalesUnit.Piece,
    quickAmounts: '',
}

const formatCurrency = (value: number) =>
    new Intl.NumberFormat('tg-TJ', {
        style: 'currency',
        currency: 'TJS',
        maximumFractionDigits: 2,
    }).format(value)

const ProductsPage = () => {
    const { t } = useTranslation()

    const [products, setProducts] = useState<ProductListDto[]>([])
    const [categories, setCategories] = useState<CategoryDto[]>([])

    const [loading, setLoading] = useState(true)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const [search, setSearch] = useState('')
    const [categoryFilter, setCategoryFilter] = useState('all')

    const [statusFilter, setStatusFilter] =
        useState<StatusFilter>('active')

    const [kitchenFilter, setKitchenFilter] =
        useState<KitchenFilter>('all')

    const [page, setPage] = useState(1)
    // Search waits until typing pauses, and only the newest answer may update the list.
    const debouncedSearch = useDebouncedValue(search)
    const beginRequest = useLatestRequest()

    // Back to the first page when a filter changes. Done while rendering (not in an effect),
    // so the list is never fetched with the old page number first.
    const filterKey = JSON.stringify([debouncedSearch, categoryFilter, statusFilter, kitchenFilter])
    const [pageFilterKey, setPageFilterKey] = useState(filterKey)

    if (pageFilterKey !== filterKey) {
        setPageFilterKey(filterKey)
        setPage(1)
    }
    const [totalCount, setTotalCount] = useState(0)
    const [totalPages, setTotalPages] = useState(0)

    const [isModalOpen, setIsModalOpen] = useState(false)
    // The product whose combo contents are being edited.
    const [comboProduct, setComboProduct] = useState<ProductListDto | null>(null)

    const [editingProductId, setEditingProductId] =
        useState<string | null>(null)

    const [form, setForm] = useState<ProductFormState>(EMPTY_FORM)
    const [formError, setFormError] = useState<string | null>(null)

    // Product options.
    const [options, setOptions] = useState<ProductOptionFormState[]>([])

    // Image state.
    const [selectedImage, setSelectedImage] = useState<File | null>(null)
    const [existingImageUrl, setExistingImageUrl] = useState<string | null>(null)
    const [removeImage, setRemoveImage] = useState(false)

    const isEditing = editingProductId !== null

    const activeCategoryOptions = useMemo(
        () => categories.filter((category) => category.isActive),
        [categories],
    )

    // Create and clean up temporary image preview URLs.
    const selectedImagePreview = useMemo(
        () => selectedImage
            ? URL.createObjectURL(selectedImage)
            : null,
        [selectedImage],
    )

    useEffect(() => {
        return () => {
            if (selectedImagePreview) {
                URL.revokeObjectURL(selectedImagePreview)
            }
        }
    }, [selectedImagePreview])

    const imagePreviewUrl =
        selectedImagePreview ??
        (removeImage ? null : getImageUrl(existingImageUrl))

    const loadCategories = useCallback(async () => {
        try {
            const response = await categoryApi.getCategories({
                page: 1,
                pageSize: 100,
                isActive: true,
            })

            setCategories(response.items)
        } catch (err) {
            setError(
                getErrorMessage(err, t('products.errors.categories')),
            )
        }
    }, [t])

    const loadProducts = useCallback(async () => {
        const isCurrent = beginRequest()
        setLoading(true)
        setError(null)

        try {
            const response = await productApi.getProducts({
                page,
                pageSize: PAGE_SIZE,
                search: debouncedSearch.trim() || undefined,
                categoryId:
                    categoryFilter === 'all'
                        ? undefined
                        : categoryFilter,
                isActive:
                    statusFilter === 'all'
                        ? undefined
                        : statusFilter === 'active',
                sendToKitchen:
                    kitchenFilter === 'all'
                        ? undefined
                        : kitchenFilter === 'yes',
            })

            if (!isCurrent()) return

            setProducts(response.items)
            setTotalCount(response.totalCount)
            setTotalPages(response.totalPages)
        } catch (err) {
            if (!isCurrent()) return

            setError(getErrorMessage(err, t('products.errors.load')))
            setProducts([])
            setTotalCount(0)
            setTotalPages(0)
        } finally {
            if (isCurrent()) setLoading(false)
        }
    }, [
        beginRequest,
        page,
        debouncedSearch,
        categoryFilter,
        statusFilter,
        kitchenFilter,
        t,
    ])

    useLoadEffect(loadCategories)
    useLoadEffect(loadProducts)

    const resetImageState = () => {
        setSelectedImage(null)
        setExistingImageUrl(null)
        setRemoveImage(false)
    }

    const resetOptions = () => {
        setOptions([])
    }

    const openCreateModal = () => {
        setEditingProductId(null)

        setForm({
            ...EMPTY_FORM,
            categoryId: activeCategoryOptions[0]?.id ?? '',
        })

        resetImageState()
        resetOptions()
        setFormError(null)
        setIsModalOpen(true)
    }

    const openEditModal = async (product: ProductListDto) => {
        setFormError(null)
        setError(null)
        setLoading(true)

        try {
            const details: ProductDto =
                await productApi.getProductById(product.id)

            setEditingProductId(details.id)

            setForm({
                categoryId: details.categoryId,
                name: details.name,
                price: String(details.price),
                unitCost: String(details.unitCost),
                sendToKitchen: details.sendToKitchen,
                unit: details.unit ?? SalesUnit.Piece,
                quickAmounts: (details.quickAmounts ?? []).join(', '),
            })

            setSelectedImage(null)
            setExistingImageUrl(details.imageUrl)
            setRemoveImage(false)

            setOptions(
                (details.options ?? []).map((option) => ({
                    name: option.name,
                    type: option.type,
                    additionalPrice: String(option.additionalPrice),
                })),
            )

            setIsModalOpen(true)
        } catch (err) {
            setError(getErrorMessage(err, t('products.errors.load')))
        } finally {
            setLoading(false)
        }
    }

    const closeModal = () => {
        if (saving) return

        setIsModalOpen(false)
        setEditingProductId(null)
        setForm(EMPTY_FORM)
        setFormError(null)
        resetImageState()
        resetOptions()
    }

    const updateForm = <K extends keyof ProductFormState>(
        key: K,
        value: ProductFormState[K],
    ) => {
        setForm((current) => ({
            ...current,
            [key]: value,
        }))
    }

    // Product option management.
    const addOption = () => {
        setOptions((current) => [
            ...current,
            {
                name: '',
                type: ProductOptionType.Remove,
                additionalPrice: '0',
            },
        ])
    }

    const updateOption = (
        index: number,
        changes: Partial<ProductOptionFormState>,
    ) => {
        setOptions((current) =>
            current.map((option, i) => {
                if (i !== index) return option

                const updated = {
                    ...option,
                    ...changes,
                }

                if (updated.type === ProductOptionType.Remove) {
                    updated.additionalPrice = '0'
                }

                return updated
            }),
        )
    }

    const removeOption = (index: number) => {
        setOptions((current) =>
            current.filter((_, i) => i !== index),
        )
    }

    const handleImageChange = (
        event: React.ChangeEvent<HTMLInputElement>,
    ) => {
        const file = event.target.files?.[0]

        // Allow selecting the same file again after removing it.
        event.target.value = ''

        if (!file) return

        if (!ALLOWED_IMAGE_TYPES.includes(file.type)) {
            setFormError(t('products.validation.imageType'))
            return
        }

        if (file.size > MAX_IMAGE_SIZE) {
            setFormError(t('products.validation.imageSize'))
            return
        }

        setFormError(null)
        setSelectedImage(file)
        setRemoveImage(false)
    }

    const handleRemoveImage = () => {
        if (selectedImage) {
            setSelectedImage(null)
            return
        }

        setRemoveImage(true)
    }

    const validateForm = (): string | null => {
        if (!form.categoryId) {
            return t('products.validation.categoryRequired')
        }

        if (!form.name.trim()) {
            return t('products.validation.nameRequired')
        }

        const price = Number(form.price)
        const unitCost = Number(form.unitCost)

        if (!form.price.trim() || !Number.isFinite(price) || price <= 0) {
            return t('products.validation.priceRequired')
        }

        if (
            !form.unitCost.trim() ||
            !Number.isFinite(unitCost) ||
            unitCost < 0
        ) {
            return t('products.validation.unitCostRequired')
        }

        // Validate product options.
        const optionNames = new Set<string>()

        for (const option of options) {
            const name = option.name.trim()

            if (!name) {
                return t('products.validation.optionNameRequired')
            }

            const additionalPrice = Number(option.additionalPrice)

            if (
                !option.additionalPrice.trim() ||
                !Number.isFinite(additionalPrice) ||
                additionalPrice < 0
            ) {
                return t('products.validation.optionPriceInvalid')
            }

            if (
                option.type === ProductOptionType.Remove &&
                additionalPrice !== 0
            ) {
                return t('products.validation.removeOptionPrice')
            }

            const key = `${name.toLowerCase()}-${option.type}`

            if (optionNames.has(key)) {
                return t('products.validation.duplicateOption')
            }

            optionNames.add(key)
        }

        return null
    }

    const resetModalAfterSave = () => {
        setIsModalOpen(false)
        setEditingProductId(null)
        setForm(EMPTY_FORM)
        setFormError(null)
        resetImageState()
        resetOptions()
    }

    const handleSubmit = async (
        event: FormEvent<HTMLFormElement>,
    ) => {
        event.preventDefault()

        const validationError = validateForm()

        if (validationError) {
            setFormError(validationError)
            return
        }

        const productOptions: ProductOptionRequest[] = options.map((option) => ({
            name: option.name.trim(),
            type: option.type,
            additionalPrice:
                option.type === ProductOptionType.Remove
                    ? 0
                    : Number(option.additionalPrice),
        }))

        setSaving(true)
        setFormError(null)

        try {
            if (editingProductId) {
                const request: UpdateProductRequest = {
                    categoryId: form.categoryId,
                    name: form.name.trim(),
                    price: Number(form.price),
                    unitCost: Number(form.unitCost),
                    sendToKitchen: form.sendToKitchen,
                    unit: form.unit,
                    quickAmounts: form.quickAmounts,
                    image: selectedImage,
                    removeImage: removeImage && !selectedImage,
                    options: productOptions,
                    replaceOptions: true,
                }

                await productApi.updateProduct(
                    editingProductId,
                    request,
                )
            } else {
                const request: CreateProductRequest = {
                    categoryId: form.categoryId,
                    name: form.name.trim(),
                    price: Number(form.price),
                    unitCost: Number(form.unitCost),
                    sendToKitchen: form.sendToKitchen,
                    unit: form.unit,
                    quickAmounts: form.quickAmounts,
                    image: selectedImage,
                    options: productOptions,
                }

                await productApi.createProduct(request)
            }

            resetModalAfterSave()
            await loadProducts()
        } catch (err) {
            const fallback = isEditing
                ? t('products.errors.update')
                : t('products.errors.create')

            setFormError(getErrorMessage(err, fallback))
        } finally {
            setSaving(false)
        }
    }

    const handleToggleStatus = async (product: ProductListDto) => {
        const action = product.isActive
            ? 'deactivate'
            : 'reactivate'

        const confirmed = window.confirm(
            t(`products.confirm.${action}`, {
                name: product.name,
            }),
        )

        if (!confirmed) return

        setError(null)

        try {
            if (product.isActive) {
                await productApi.deactivateProduct(product.id)
            } else {
                await productApi.reactivateProduct(product.id)
            }

            await loadProducts()
        } catch (err) {
            setError(
                getErrorMessage(err, t('products.errors.status')),
            )
        }
    }

    const handleRefresh = async () => {
        await Promise.all([
            loadProducts(),
            loadCategories(),
        ])
    }

    const handlePreviousPage = () => {
        setPage((current) => Math.max(1, current - 1))
    }

    const handleNextPage = () => {
        setPage((current) =>
            totalPages > 0
                ? Math.min(totalPages, current + 1)
                : current + 1,
        )
    }

    return (
        <div className="space-y-6">
            {/* Header */}
            <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
                <div>
                    <h1 className="text-2xl font-bold text-text-primary">
                        {t('products.title')}
                    </h1>

                    <p className="mt-1 text-sm text-text-secondary">
                        {t('products.subtitle')}
                    </p>
                </div>

                <div className="flex items-center gap-2">
                    <button
                        type="button"
                        onClick={handleRefresh}
                        disabled={loading}
                        className="inline-flex items-center justify-center gap-2 rounded-xl border border-white/10 bg-surface px-4 py-2.5 text-sm font-medium text-text-primary transition hover:bg-white/5 disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <RefreshCw
                            size={16}
                            className={loading ? 'animate-spin' : ''}
                        />
                        {t('products.actions.refresh')}
                    </button>

                    <button
                        type="button"
                        onClick={openCreateModal}
                        disabled={activeCategoryOptions.length === 0}
                        className="inline-flex items-center justify-center gap-2 rounded-xl bg-brand-yellow px-4 py-2.5 text-sm font-semibold text-black transition hover:brightness-95 disabled:cursor-not-allowed disabled:opacity-50"
                    >
                        <Plus size={17} />
                        {t('products.actions.add')}
                    </button>
                </div>
            </div>

            {/* Summary */}
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <div className="rounded-2xl border border-white/10 bg-surface p-5">
                    <div className="flex items-center justify-between">
                        <div>
                            <p className="text-sm text-text-secondary">
                                {t('products.stats.matchingProducts')}
                            </p>

                            <p className="mt-2 text-2xl font-bold text-text-primary">
                                {totalCount}
                            </p>
                        </div>

                        <div className="rounded-xl bg-brand-yellow/10 p-3 text-brand-yellow">
                            <Package size={22} />
                        </div>
                    </div>
                </div>

                <div className="rounded-2xl border border-white/10 bg-surface p-5">
                    <div className="flex items-center justify-between">
                        <div>
                            <p className="text-sm text-text-secondary">
                                {t('products.stats.availableCategories')}
                            </p>

                            <p className="mt-2 text-2xl font-bold text-text-primary">
                                {activeCategoryOptions.length}
                            </p>
                        </div>

                        <div className="rounded-xl bg-brand-yellow/10 p-3 text-brand-yellow">
                            <Package size={22} />
                        </div>
                    </div>
                </div>
            </div>

            {/* Filters */}
            <div className="rounded-2xl border border-white/10 bg-surface p-4">
                <div className="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-4">
                    <div className="relative">
                        <Search
                            size={17}
                            className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary"
                        />

                        <input
                            type="text"
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            placeholder={t('products.filters.search')}
                            className="w-full rounded-xl border border-white/10 bg-background py-2.5 pl-10 pr-4 text-sm text-text-primary outline-none transition placeholder:text-text-secondary focus:border-brand-yellow"
                        />
                    </div>

                    <select
                        value={categoryFilter}
                        onChange={(event) => setCategoryFilter(event.target.value)}
                        className="rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none focus:border-brand-yellow"
                    >
                        <option value="all">
                            {t('products.filters.allCategories')}
                        </option>

                        {activeCategoryOptions.map((category) => (
                            <option key={category.id} value={category.id}>
                                {category.name}
                            </option>
                        ))}
                    </select>

                    <select
                        value={statusFilter}
                        onChange={(event) =>
                            setStatusFilter(event.target.value as StatusFilter)
                        }
                        className="rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none focus:border-brand-yellow"
                    >
                        <option value="active">
                            {t('products.filters.active')}
                        </option>
                        <option value="inactive">
                            {t('products.filters.inactive')}
                        </option>
                        <option value="all">
                            {t('products.filters.allStatuses')}
                        </option>
                    </select>

                    <select
                        value={kitchenFilter}
                        onChange={(event) =>
                            setKitchenFilter(event.target.value as KitchenFilter)
                        }
                        className="rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none focus:border-brand-yellow"
                    >
                        <option value="all">
                            {t('products.filters.kitchenAll')}
                        </option>
                        <option value="yes">
                            {t('products.filters.kitchenYes')}
                        </option>
                        <option value="no">
                            {t('products.filters.kitchenNo')}
                        </option>
                    </select>
                </div>
            </div>

            {/* Error */}
            {error && (
                <div className="flex items-start gap-3 rounded-xl border border-red-500/20 bg-red-500/10 p-4 text-sm text-red-500">
                    <AlertCircle size={18} className="mt-0.5 shrink-0" />

                    <p className="flex-1">{error}</p>

                    <button
                        type="button"
                        onClick={() => setError(null)}
                        className="rounded-lg p-1 transition hover:bg-red-500/10"
                    >
                        <X size={16} />
                    </button>
                </div>
            )}

            {/* Products table */}
            <div className="overflow-hidden rounded-2xl border border-white/10 bg-surface">
                <div className="flex items-center justify-between border-b border-white/10 px-5 py-4">
                    <div>
                        <h2 className="font-semibold text-text-primary">
                            {t('products.table.title')}
                        </h2>

                        <p className="mt-1 text-xs text-text-secondary">
                            {t('products.table.found', {
                                count: totalCount,
                            })}
                        </p>
                    </div>
                </div>

                {loading ? (
                    <div className="flex min-h-64 items-center justify-center">
                        <Loader2
                            size={28}
                            className="animate-spin text-brand-yellow"
                        />
                    </div>
                ) : products.length === 0 ? (
                    <div className="flex min-h-64 flex-col items-center justify-center gap-3 text-text-secondary">
                        <Package size={36} />
                        <p>{t('products.table.empty')}</p>
                    </div>
                ) : (
                    <>
                        <div className="overflow-x-auto">
                            <table className="w-full min-w-[850px] text-left text-sm">
                                <thead className="border-b border-white/10 bg-background/50 text-text-secondary">
                                <tr>
                                    <th className="px-5 py-4 font-medium">
                                        {t('products.form.image')}
                                    </th>

                                    <th className="px-5 py-4 font-medium">
                                        {t('products.table.product')}
                                    </th>

                                    <th className="px-5 py-4 font-medium">
                                        {t('products.table.category')}
                                    </th>

                                    <th className="px-5 py-4 font-medium">
                                        {t('products.table.price')}
                                    </th>

                                    <th className="px-5 py-4 font-medium">
                                        {t('products.table.kitchen')}
                                    </th>

                                    <th className="px-5 py-4 font-medium">
                                        {t('products.table.status')}
                                    </th>

                                    <th className="px-5 py-4 text-right font-medium">
                                        {t('products.table.actions')}
                                    </th>
                                </tr>
                                </thead>

                                <tbody className="divide-y divide-white/5">
                                {products.map((product) => (
                                    <tr
                                        key={product.id}
                                        className="transition hover:bg-white/[0.02]"
                                    >
                                        <td className="px-5 py-3">
                                            {product.imageUrl ? (
                                                <img
                                                    src={getImageUrl(product.imageUrl) ?? undefined}
                                                    alt={product.name}
                                                    loading="lazy"
                                                    className="h-12 w-12 rounded-lg object-cover"
                                                />
                                            ) : (
                                                <div className="flex h-12 w-12 items-center justify-center rounded-lg bg-background text-text-secondary">
                                                    <Package size={20} />
                                                </div>
                                            )}
                                        </td>

                                        <td className="px-5 py-4">
                                            <div className="flex items-center gap-2 font-medium text-text-primary">
                                                {product.name}
                                                {product.isCombo && (
                                                    <span className="inline-flex items-center gap-1 rounded-md bg-brand-yellow/10 px-2 py-0.5 text-xs font-medium text-brand-yellow">
                                                        <Layers size={12} />
                                                        {t('combo.badge')}
                                                    </span>
                                                )}
                                            </div>

                                            <div className="mt-1 text-xs text-text-secondary">
                                                {product.id}
                                            </div>
                                        </td>

                                        <td className="px-5 py-4 text-text-secondary">
                                            {product.categoryName}
                                        </td>

                                        <td className="px-5 py-4 font-semibold text-text-primary">
                                            {formatCurrency(product.price)}
                                            {(product.unit ?? 0) !== 0 && ` / ${unitLabel(product.unit)}`}
                                        </td>

                                        <td className="px-5 py-4">
                                            {product.sendToKitchen ? (
                                                <span className="inline-flex items-center gap-1.5 rounded-lg bg-brand-yellow/10 px-2.5 py-1.5 text-xs font-medium text-brand-yellow">
                                                        <ChefHat size={14} />
                                                    {t('products.status.yes')}
                                                    </span>
                                            ) : (
                                                <span className="text-xs text-text-secondary">
                                                        {t('products.status.no')}
                                                    </span>
                                            )}
                                        </td>

                                        <td className="px-5 py-4">
                                            {product.isActive ? (
                                                <span className="inline-flex rounded-lg bg-green-500/10 px-2.5 py-1.5 text-xs font-medium text-green-500">
                                                        {t('products.status.active')}
                                                    </span>
                                            ) : (
                                                <span className="inline-flex rounded-lg bg-red-500/10 px-2.5 py-1.5 text-xs font-medium text-red-400">
                                                        {t('products.status.inactive')}
                                                    </span>
                                            )}
                                        </td>

                                        <td className="px-5 py-4">
                                            <div className="flex items-center justify-end gap-2">
                                                <button
                                                    type="button"
                                                    onClick={() => openEditModal(product)}
                                                    title={t('products.actions.edit')}
                                                    className="rounded-lg border border-white/10 p-2 text-text-secondary transition hover:border-brand-yellow/40 hover:text-brand-yellow"
                                                >
                                                    <Pencil size={16} />
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => setComboProduct(product)}
                                                    title={t('combo.edit')}
                                                    className={`rounded-lg border border-white/10 p-2 transition hover:border-brand-yellow/40 hover:text-brand-yellow ${
                                                        product.isCombo ? 'text-brand-yellow' : 'text-text-secondary'
                                                    }`}
                                                >
                                                    <Layers size={16} />
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() => handleToggleStatus(product)}
                                                    title={
                                                        product.isActive
                                                            ? t('products.actions.deactivate')
                                                            : t('products.actions.reactivate')
                                                    }
                                                    className={`rounded-lg border border-white/10 p-2 transition ${
                                                        product.isActive
                                                            ? 'text-red-400 hover:border-red-500/40 hover:bg-red-500/10'
                                                            : 'text-green-500 hover:border-green-500/40 hover:bg-green-500/10'
                                                    }`}
                                                >
                                                    <Power size={16} />
                                                </button>
                                            </div>
                                        </td>
                                    </tr>
                                ))}
                                </tbody>
                            </table>
                        </div>

                        {/* Pagination */}
                        <div className="flex flex-col gap-3 border-t border-white/10 px-5 py-4 sm:flex-row sm:items-center sm:justify-between">
                            <p className="text-sm text-text-secondary">
                                {t('products.pagination.page', {
                                    page,
                                    totalPages: Math.max(totalPages, 1),
                                })}

                                <span className="mx-2">·</span>

                                {t('products.pagination.total', {
                                    count: totalCount,
                                })}
                            </p>

                            <div className="flex items-center gap-2">
                                <button
                                    type="button"
                                    onClick={handlePreviousPage}
                                    disabled={page <= 1}
                                    className="inline-flex items-center gap-1 rounded-lg border border-white/10 px-3 py-2 text-sm text-text-primary transition hover:bg-white/5 disabled:cursor-not-allowed disabled:opacity-40"
                                >
                                    <ChevronLeft size={16} />
                                    {t('products.pagination.previous')}
                                </button>

                                <button
                                    type="button"
                                    onClick={handleNextPage}
                                    disabled={
                                        totalPages === 0 || page >= totalPages
                                    }
                                    className="inline-flex items-center gap-1 rounded-lg border border-white/10 px-3 py-2 text-sm text-text-primary transition hover:bg-white/5 disabled:cursor-not-allowed disabled:opacity-40"
                                >
                                    {t('products.pagination.next')}
                                    <ChevronRight size={16} />
                                </button>
                            </div>
                        </div>
                    </>
                )}
            </div>

            {comboProduct && (
                <ComboEditor
                    product={comboProduct}
                    formatCurrency={formatCurrency}
                    onClose={() => setComboProduct(null)}
                    onSaved={() => {
                        setComboProduct(null)
                        void loadProducts()
                    }}
                />
            )}

            {/* Create / Edit modal */}
            {isModalOpen && (
                <div
                    className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/70 p-4"
                    onMouseDown={(event) => {
                        if (event.target === event.currentTarget) {
                            closeModal()
                        }
                    }}
                >
                    <div className="my-auto w-full max-w-xl rounded-2xl border border-white/10 bg-surface shadow-2xl">
                        {/* Modal header */}
                        <div className="flex items-center justify-between border-b border-white/10 px-5 py-4">
                            <div>
                                <h2 className="text-lg font-bold text-text-primary">
                                    {isEditing
                                        ? t('products.modal.editTitle')
                                        : t('products.modal.createTitle')}
                                </h2>

                                <p className="mt-1 text-sm text-text-secondary">
                                    {isEditing
                                        ? t('products.modal.editDescription')
                                        : t('products.modal.createDescription')}
                                </p>
                            </div>

                            <button
                                type="button"
                                onClick={closeModal}
                                disabled={saving}
                                className="rounded-lg p-2 text-text-secondary transition hover:bg-white/5 hover:text-text-primary disabled:opacity-50"
                            >
                                <X size={20} />
                            </button>
                        </div>

                        <form onSubmit={handleSubmit}>
                            <div className="max-h-[70vh] space-y-4 overflow-y-auto p-5">
                                {formError && (
                                    <div className="flex items-start gap-2 rounded-xl border border-red-500/20 bg-red-500/10 p-3 text-sm text-red-400">
                                        <AlertCircle
                                            size={17}
                                            className="mt-0.5 shrink-0"
                                        />
                                        <span>{formError}</span>
                                    </div>
                                )}

                                {/* Image upload */}
                                <div>
                                    <label className="mb-2 block text-sm font-medium text-text-primary">
                                        {t('products.form.image')}
                                    </label>

                                    {imagePreviewUrl ? (
                                        <div className="relative overflow-hidden rounded-xl border border-white/10 bg-background">
                                            <img
                                                src={imagePreviewUrl}
                                                alt={form.name || 'Product preview'}
                                                className="h-48 w-full object-contain"
                                            />

                                            <button
                                                type="button"
                                                onClick={handleRemoveImage}
                                                disabled={saving}
                                                className="absolute right-3 top-3 inline-flex items-center gap-2 rounded-lg bg-red-500/90 px-3 py-2 text-xs font-semibold text-white transition hover:bg-red-600 disabled:opacity-50"
                                            >
                                                <Trash2 size={14} />
                                                {t('products.form.removeImage')}
                                            </button>
                                        </div>
                                    ) : (
                                        <label className="flex cursor-pointer flex-col items-center justify-center gap-2 rounded-xl border border-dashed border-white/20 bg-background px-4 py-8 text-center transition hover:border-brand-yellow/50">
                                            <ImagePlus
                                                size={30}
                                                className="text-text-secondary"
                                            />

                                            <span className="text-sm font-medium text-text-primary">
                                                {t('products.form.selectImage')}
                                            </span>

                                            <span className="text-xs text-text-secondary">
                                                {t('products.form.imageHint')}
                                            </span>

                                            <input
                                                type="file"
                                                accept="image/jpeg,image/png,image/webp"
                                                onChange={handleImageChange}
                                                disabled={saving}
                                                className="hidden"
                                            />
                                        </label>
                                    )}

                                    {imagePreviewUrl && (
                                        <label className="mt-3 inline-flex cursor-pointer items-center gap-2 rounded-lg border border-white/10 px-3 py-2 text-sm text-text-secondary transition hover:bg-white/5 hover:text-text-primary">
                                            <ImagePlus size={15} />
                                            {t('products.form.replaceImage')}

                                            <input
                                                type="file"
                                                accept="image/jpeg,image/png,image/webp"
                                                onChange={handleImageChange}
                                                disabled={saving}
                                                className="hidden"
                                            />
                                        </label>
                                    )}
                                </div>

                                {/* Name */}
                                <div>
                                    <label className="mb-2 block text-sm font-medium text-text-primary">
                                        {t('products.form.name')}
                                    </label>

                                    <input
                                        type="text"
                                        value={form.name}
                                        onChange={(event) =>
                                            updateForm('name', event.target.value)
                                        }
                                        placeholder={t('products.form.namePlaceholder')}
                                        maxLength={150}
                                        required
                                        className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                                    />
                                </div>

                                {/* Category */}
                                <div>
                                    <label className="mb-2 block text-sm font-medium text-text-primary">
                                        {t('products.form.category')}
                                    </label>

                                    <select
                                        value={form.categoryId}
                                        onChange={(event) =>
                                            updateForm('categoryId', event.target.value)
                                        }
                                        required
                                        className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                    >
                                        <option value="" disabled>
                                            {t('products.form.categoryPlaceholder')}
                                        </option>

                                        {activeCategoryOptions.map((category) => (
                                            <option
                                                key={category.id}
                                                value={category.id}
                                            >
                                                {category.name}
                                            </option>
                                        ))}
                                    </select>
                                </div>

                                {/* Price and cost */}
                                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                                    <div>
                                        <label className="mb-2 block text-sm font-medium text-text-primary">
                                            {t('products.form.price')}
                                        </label>

                                        <input
                                            type="number"
                                            min="0.01"
                                            step="0.01"
                                            value={form.price}
                                            onChange={(event) =>
                                                updateForm('price', event.target.value)
                                            }
                                            placeholder="0.00"
                                            required
                                            className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                                        />
                                    </div>

                                    <div>
                                        <label className="mb-2 block text-sm font-medium text-text-primary">
                                            {t('products.form.unitCost')}
                                        </label>

                                        <input
                                            type="number"
                                            min="0"
                                            step="0.01"
                                            value={form.unitCost}
                                            onChange={(event) =>
                                                updateForm('unitCost', event.target.value)
                                            }
                                            placeholder="0.00"
                                            required
                                            className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                                        />
                                    </div>
                                </div>

                                {/* Sales unit and quick amounts for the till */}
                                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                                    <div>
                                        <label className="mb-1.5 block text-sm font-medium text-text-primary" htmlFor="product-unit">
                                            {t('products.form.unit')}
                                        </label>
                                        <select
                                            id="product-unit"
                                            value={form.unit}
                                            onChange={(event) => updateForm('unit', Number(event.target.value))}
                                            className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                        >
                                            {SALES_UNITS.map((unit) => (
                                                <option key={unit} value={unit}>
                                                    {t(`units.long.${unit}`)}
                                                </option>
                                            ))}
                                        </select>
                                        <p className="mt-1 text-xs text-text-secondary">
                                            {t('products.form.unitHint')}
                                        </p>
                                    </div>

                                    <div>
                                        <label className="mb-1.5 block text-sm font-medium text-text-primary" htmlFor="product-quick-amounts">
                                            {t('products.form.quickAmounts')}
                                        </label>
                                        <input
                                            id="product-quick-amounts"
                                            type="text"
                                            inputMode="decimal"
                                            value={form.quickAmounts}
                                            onChange={(event) => updateForm('quickAmounts', event.target.value)}
                                            maxLength={100}
                                            placeholder={isWholeUnit(form.unit) ? '1, 2, 5' : '1, 5, 10, 25'}
                                            className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                                        />
                                        <p className="mt-1 text-xs text-text-secondary">
                                            {t('products.form.quickAmountsHint', { unit: unitLabel(form.unit) })}
                                        </p>
                                    </div>
                                </div>

                                {/* Send to kitchen */}
                                <label className="flex cursor-pointer items-start gap-3 rounded-xl border border-white/10 bg-background p-4">
                                    <input
                                        type="checkbox"
                                        checked={form.sendToKitchen}
                                        onChange={(event) =>
                                            updateForm(
                                                'sendToKitchen',
                                                event.target.checked,
                                            )
                                        }
                                        className="mt-0.5 h-4 w-4 accent-[#FFD60A]"
                                    />

                                    <span>
                                        <span className="block text-sm font-medium text-text-primary">
                                            {t('products.form.sendToKitchen')}
                                        </span>

                                        <span className="mt-1 block text-xs text-text-secondary">
                                            {t('products.form.sendToKitchenDescription')}
                                        </span>
                                    </span>
                                </label>

                                {/* Product options */}
                                <div className="space-y-3">
                                    <div className="flex items-center justify-between gap-3">
                                        <div>
                                            <h3 className="text-sm font-semibold text-text-primary">
                                                {t('products.options.title')}
                                            </h3>

                                            <p className="mt-1 text-xs text-text-secondary">
                                                {t('products.options.description')}
                                            </p>
                                        </div>

                                        <button
                                            type="button"
                                            onClick={addOption}
                                            disabled={saving}
                                            className="inline-flex shrink-0 items-center gap-1.5 rounded-lg border border-brand-yellow/30 px-3 py-2 text-sm font-medium text-brand-yellow transition hover:bg-brand-yellow/10 disabled:opacity-50"
                                        >
                                            <Plus size={15} />
                                            {t('products.options.add')}
                                        </button>
                                    </div>

                                    {options.length === 0 ? (
                                        <div className="rounded-xl border border-dashed border-white/10 bg-background p-4 text-center text-sm text-text-secondary">
                                            {t('products.options.empty')}
                                        </div>
                                    ) : (
                                        <div className="space-y-3">
                                            {options.map((option, index) => (
                                                <div
                                                    key={index}
                                                    className="rounded-xl border border-white/10 bg-background p-3"
                                                >
                                                    <div className="flex items-start gap-2">
                                                        <div className="min-w-0 flex-1 space-y-3">
                                                            <div>
                                                                <label className="mb-1.5 block text-xs font-medium text-text-secondary">
                                                                    {t('products.options.name')}
                                                                </label>

                                                                <input
                                                                    type="text"
                                                                    value={option.name}
                                                                    onChange={(event) =>
                                                                        updateOption(index, {
                                                                            name: event.target.value,
                                                                        })
                                                                    }
                                                                    maxLength={150}
                                                                    placeholder={t('products.options.namePlaceholder')}
                                                                    disabled={saving}
                                                                    className="w-full rounded-lg border border-white/10 bg-surface px-3 py-2 text-sm text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                                                                />
                                                            </div>

                                                            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                                                                <div>
                                                                    <label className="mb-1.5 block text-xs font-medium text-text-secondary">
                                                                        {t('products.options.type')}
                                                                    </label>

                                                                    <select
                                                                        value={option.type}
                                                                        onChange={(event) =>
                                                                            updateOption(index, {
                                                                                type: Number(event.target.value) as ProductOptionType,
                                                                            })
                                                                        }
                                                                        disabled={saving}
                                                                        className="w-full rounded-lg border border-white/10 bg-surface px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow"
                                                                    >
                                                                        <option value={ProductOptionType.Remove}>
                                                                            {t('products.options.remove')}
                                                                        </option>

                                                                        <option value={ProductOptionType.Extra}>
                                                                            {t('products.options.extra')}
                                                                        </option>
                                                                    </select>
                                                                </div>

                                                                <div>
                                                                    <label className="mb-1.5 block text-xs font-medium text-text-secondary">
                                                                        {t('products.options.additionalPrice')}
                                                                    </label>

                                                                    <input
                                                                        type="number"
                                                                        min="0"
                                                                        step="0.01"
                                                                        value={option.additionalPrice}
                                                                        onChange={(event) =>
                                                                            updateOption(index, {
                                                                                additionalPrice: event.target.value,
                                                                            })
                                                                        }
                                                                        disabled={
                                                                            saving ||
                                                                            option.type === ProductOptionType.Remove
                                                                        }
                                                                        className="w-full rounded-lg border border-white/10 bg-surface px-3 py-2 text-sm text-text-primary outline-none focus:border-brand-yellow disabled:cursor-not-allowed disabled:opacity-50"
                                                                    />
                                                                </div>
                                                            </div>
                                                        </div>

                                                        <button
                                                            type="button"
                                                            onClick={() => removeOption(index)}
                                                            disabled={saving}
                                                            title={t('products.options.removeOption')}
                                                            className="mt-6 rounded-lg p-2 text-red-400 transition hover:bg-red-500/10 disabled:opacity-50"
                                                        >
                                                            <Trash2 size={17} />
                                                        </button>
                                                    </div>
                                                </div>
                                            ))}
                                        </div>
                                    )}
                                </div>
                            </div>

                            {/* Modal footer */}
                            <div className="flex flex-col-reverse gap-2 border-t border-white/10 px-5 py-4 sm:flex-row sm:justify-end">
                                <button
                                    type="button"
                                    onClick={closeModal}
                                    disabled={saving}
                                    className="rounded-xl border border-white/10 px-4 py-2.5 text-sm font-medium text-text-primary transition hover:bg-white/5 disabled:opacity-50"
                                >
                                    {t('products.actions.cancel')}
                                </button>

                                <button
                                    type="submit"
                                    disabled={saving}
                                    className="inline-flex items-center justify-center gap-2 rounded-xl bg-brand-yellow px-5 py-2.5 text-sm font-semibold text-black transition hover:brightness-95 disabled:cursor-not-allowed disabled:opacity-60"
                                >
                                    {saving && (
                                        <Loader2
                                            size={16}
                                            className="animate-spin"
                                        />
                                    )}

                                    {isEditing
                                        ? t('products.actions.save')
                                        : t('products.actions.create')}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}
        </div>
    )
}

export default ProductsPage
