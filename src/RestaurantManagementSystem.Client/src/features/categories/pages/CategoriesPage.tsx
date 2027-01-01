
import { useCallback, useState } from 'react'
import type { FormEvent } from 'react'
import {
    Search,
    RefreshCw,
    Plus,
    Pencil,
    Power,
    X,
    Tags,
    ChevronLeft,
    ChevronRight,
    AlertCircle,
    Loader2,
    FolderOpen,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import categoryApi from '../../../services/api/categoryApi'

import type {
    CategoryDto,
    CreateCategoryRequest,
} from '../types/category.types'
import { getApiErrorMessage as getErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useDebouncedValue } from '../../../hooks/useDebouncedValue'
import { useLatestRequest } from '../../../hooks/useLatestRequest'

const PAGE_SIZE = 10

type StatusFilter = 'all' | 'active' | 'inactive'

interface CategoryFormState {
    name: string
}

const EMPTY_FORM: CategoryFormState = {
    name: '',
}

const CategoriesPage = () => {
    const { t } = useTranslation()

    const [categories, setCategories] = useState<CategoryDto[]>([])

    const [loading, setLoading] = useState(true)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState<string | null>(null)

    const [search, setSearch] = useState('')
    const [statusFilter, setStatusFilter] =
        useState<StatusFilter>('active')

    const [page, setPage] = useState(1)
    // Search waits until typing pauses, and only the newest answer may update the list.
    const debouncedSearch = useDebouncedValue(search)
    const beginRequest = useLatestRequest()

    // Back to the first page when a filter changes. Done while rendering (not in an effect),
    // so the list is never fetched with the old page number first.
    const filterKey = JSON.stringify([debouncedSearch, statusFilter])
    const [pageFilterKey, setPageFilterKey] = useState(filterKey)

    if (pageFilterKey !== filterKey) {
        setPageFilterKey(filterKey)
        setPage(1)
    }
    const [totalCount, setTotalCount] = useState(0)
    const [totalPages, setTotalPages] = useState(0)

    const [isModalOpen, setIsModalOpen] = useState(false)
    const [editingCategoryId, setEditingCategoryId] =
        useState<string | null>(null)

    const [form, setForm] = useState<CategoryFormState>(EMPTY_FORM)
    const [formError, setFormError] = useState<string | null>(null)

    const isEditing = editingCategoryId !== null

    const activeCount = categories.filter(
        (category) => category.isActive,
    ).length

    const inactiveCount = categories.filter(
        (category) => !category.isActive,
    ).length

    const loadCategories = useCallback(async () => {
        const isCurrent = beginRequest()
        setLoading(true)
        setError(null)

        try {
            const response = await categoryApi.getCategories({
                page,
                pageSize: PAGE_SIZE,
                search: debouncedSearch.trim() || undefined,
                isActive:
                    statusFilter === 'all'
                        ? undefined
                        : statusFilter === 'active',
            })

            if (!isCurrent()) return

            setCategories(response.items)
            setTotalCount(response.totalCount)
            setTotalPages(response.totalPages)
        } catch (err) {
            if (!isCurrent()) return

            setError(
                getErrorMessage(err, t('categories.errors.load')),
            )
            setCategories([])
            setTotalCount(0)
            setTotalPages(0)
        } finally {
            if (isCurrent()) setLoading(false)
        }
    }, [page, debouncedSearch, statusFilter, t, beginRequest])

    useLoadEffect(loadCategories)

    const openCreateModal = () => {
        setEditingCategoryId(null)
        setForm(EMPTY_FORM)
        setFormError(null)
        setIsModalOpen(true)
    }

    const openEditModal = async (category: CategoryDto) => {
        setFormError(null)
        setError(null)
        setLoading(true)

        try {
            const details = await categoryApi.getCategoryById(category.id)

            setEditingCategoryId(details.id)
            setForm({
                name: details.name,
            })
            setIsModalOpen(true)
        } catch (err) {
            setError(
                getErrorMessage(err, t('categories.errors.load')),
            )
        } finally {
            setLoading(false)
        }
    }

    const closeModal = () => {
        if (saving) return

        setIsModalOpen(false)
        setEditingCategoryId(null)
        setForm(EMPTY_FORM)
        setFormError(null)
    }

    const validateForm = (): string | null => {
        if (!form.name.trim()) {
            return t('categories.validation.nameRequired')
        }

        return null
    }

    const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault()

        const validationError = validateForm()

        if (validationError) {
            setFormError(validationError)
            return
        }

        const request: CreateCategoryRequest = {
            name: form.name.trim(),
        }

        setSaving(true)
        setFormError(null)

        try {
            if (editingCategoryId) {
                await categoryApi.updateCategory(
                    editingCategoryId,
                    request,
                )
            } else {
                await categoryApi.createCategory(request)
            }

            setIsModalOpen(false)
            setEditingCategoryId(null)
            setForm(EMPTY_FORM)
            setFormError(null)

            await loadCategories()
        } catch (err) {
            const fallback = isEditing
                ? t('categories.errors.update')
                : t('categories.errors.create')

            setFormError(getErrorMessage(err, fallback))
        } finally {
            setSaving(false)
        }
    }

    const handleToggleStatus = async (category: CategoryDto) => {
        const action = category.isActive ? 'deactivate' : 'reactivate'

        const confirmed = window.confirm(
            t(`categories.confirm.${action}`, {
                name: category.name,
            }),
        )

        if (!confirmed) return

        setError(null)

        try {
            if (category.isActive) {
                await categoryApi.deactivateCategory(category.id)
            } else {
                await categoryApi.reactivateCategory(category.id)
            }

            await loadCategories()
        } catch (err) {
            setError(
                getErrorMessage(err, t('categories.errors.status')),
            )
        }
    }

    const handleRefresh = async () => {
        await loadCategories()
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
                        {t('categories.title')}
                    </h1>
                    <p className="mt-1 text-sm text-text-secondary">
                        {t('categories.subtitle')}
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
                        {t('categories.actions.refresh')}
                    </button>

                    <button
                        type="button"
                        onClick={openCreateModal}
                        className="inline-flex items-center justify-center gap-2 rounded-xl bg-brand-yellow px-4 py-2.5 text-sm font-semibold text-black transition hover:brightness-95"
                    >
                        <Plus size={17} />
                        {t('categories.actions.add')}
                    </button>
                </div>
            </div>

            {/* Summary */}
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
                <div className="rounded-2xl border border-white/10 bg-surface p-5">
                    <div className="flex items-center justify-between">
                        <div>
                            <p className="text-sm text-text-secondary">
                                {t('categories.stats.total')}
                            </p>
                            <p className="mt-2 text-2xl font-bold text-text-primary">
                                {totalCount}
                            </p>
                        </div>
                        <div className="rounded-xl bg-brand-yellow/10 p-3 text-brand-yellow">
                            <Tags size={22} />
                        </div>
                    </div>
                </div>

                <div className="rounded-2xl border border-white/10 bg-surface p-5">
                    <div className="flex items-center justify-between">
                        <div>
                            <p className="text-sm text-text-secondary">
                                {t('categories.stats.active')}
                            </p>
                            <p className="mt-2 text-2xl font-bold text-green-500">
                                {activeCount}
                            </p>
                        </div>
                        <div className="rounded-xl bg-green-500/10 p-3 text-green-500">
                            <FolderOpen size={22} />
                        </div>
                    </div>
                </div>

                <div className="rounded-2xl border border-white/10 bg-surface p-5">
                    <div className="flex items-center justify-between">
                        <div>
                            <p className="text-sm text-text-secondary">
                                {t('categories.stats.inactive')}
                            </p>
                            <p className="mt-2 text-2xl font-bold text-red-400">
                                {inactiveCount}
                            </p>
                        </div>
                        <div className="rounded-xl bg-red-500/10 p-3 text-red-400">
                            <FolderOpen size={22} />
                        </div>
                    </div>
                </div>
            </div>

            {/* Filters */}
            <div className="rounded-2xl border border-white/10 bg-surface p-4">
                <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
                    <div className="relative">
                        <Search
                            size={17}
                            className="absolute left-3 top-1/2 -translate-y-1/2 text-text-secondary"
                        />
                        <input
                            type="text"
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            placeholder={t('categories.filters.search')}
                            className="w-full rounded-xl border border-white/10 bg-background py-2.5 pl-10 pr-4 text-sm text-text-primary outline-none transition placeholder:text-text-secondary focus:border-brand-yellow"
                        />
                    </div>

                    <select
                        value={statusFilter}
                        onChange={(event) =>
                            setStatusFilter(event.target.value as StatusFilter)
                        }
                        className="rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none focus:border-brand-yellow"
                    >
                        <option value="active">
                            {t('categories.filters.active')}
                        </option>
                        <option value="inactive">
                            {t('categories.filters.inactive')}
                        </option>
                        <option value="all">
                            {t('categories.filters.allStatuses')}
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

            {/* Categories table */}
            <div className="overflow-hidden rounded-2xl border border-white/10 bg-surface">
                <div className="flex items-center justify-between border-b border-white/10 px-5 py-4">
                    <div>
                        <h2 className="font-semibold text-text-primary">
                            {t('categories.table.title')}
                        </h2>
                        <p className="mt-1 text-xs text-text-secondary">
                            {t('categories.table.found', {
                                count: totalCount,
                            })}
                        </p>
                    </div>
                </div>

                {loading ? (
                    <div className="flex min-h-64 flex-col items-center justify-center gap-3 text-text-secondary">
                        <Loader2
                            size={28}
                            className="animate-spin text-brand-yellow"
                        />
                        <p className="text-sm">
                            {t('categories.loading')}
                        </p>
                    </div>
                ) : categories.length === 0 ? (
                    <div className="flex min-h-64 flex-col items-center justify-center px-4 text-center">
                        <div className="mb-3 rounded-2xl bg-white/5 p-4 text-text-secondary">
                            <Tags size={30} />
                        </div>
                        <h3 className="font-semibold text-text-primary">
                            {t('categories.table.emptyTitle')}
                        </h3>
                        <p className="mt-1 max-w-sm text-sm text-text-secondary">
                            {t('categories.table.emptyDescription')}
                        </p>
                        <button
                            type="button"
                            onClick={openCreateModal}
                            className="mt-4 inline-flex items-center gap-2 rounded-xl bg-brand-yellow px-4 py-2 text-sm font-semibold text-black"
                        >
                            <Plus size={16} />
                            {t('categories.actions.add')}
                        </button>
                    </div>
                ) : (
                    <>
                        <div className="overflow-x-auto">
                            <table className="w-full min-w-[650px] text-left text-sm">
                                <thead className="border-b border-white/10 bg-background/50 text-xs uppercase tracking-wide text-text-secondary">
                                <tr>
                                    <th className="px-5 py-4 font-medium">
                                        {t('categories.table.name')}
                                    </th>
                                    <th className="px-5 py-4 font-medium">
                                        {t('categories.table.createdAt')}
                                    </th>
                                    <th className="px-5 py-4 font-medium">
                                        {t('categories.table.status')}
                                    </th>
                                    <th className="px-5 py-4 text-right font-medium">
                                        {t('categories.table.actions')}
                                    </th>
                                </tr>
                                </thead>

                                <tbody className="divide-y divide-white/5">
                                {categories.map((category) => (
                                    <tr
                                        key={category.id}
                                        className="transition hover:bg-white/[0.02]"
                                    >
                                        <td className="px-5 py-4">
                                            <div className="font-medium text-text-primary">
                                                {category.name}
                                            </div>
                                            <div className="mt-1 text-xs text-text-secondary">
                                                {category.id}
                                            </div>
                                        </td>

                                        <td className="px-5 py-4 text-text-secondary">
                                            {new Date(
                                                category.createdAtUtc,
                                            ).toLocaleDateString()}
                                        </td>

                                        <td className="px-5 py-4">
                                            {category.isActive ? (
                                                <span className="inline-flex rounded-lg bg-green-500/10 px-2.5 py-1.5 text-xs font-medium text-green-500">
                                                        {t('categories.status.active')}
                                                    </span>
                                            ) : (
                                                <span className="inline-flex rounded-lg bg-red-500/10 px-2.5 py-1.5 text-xs font-medium text-red-400">
                                                        {t('categories.status.inactive')}
                                                    </span>
                                            )}
                                        </td>

                                        <td className="px-5 py-4">
                                            <div className="flex items-center justify-end gap-2">
                                                <button
                                                    type="button"
                                                    onClick={() =>
                                                        openEditModal(category)
                                                    }
                                                    title={t('categories.actions.edit')}
                                                    className="rounded-lg border border-white/10 p-2 text-text-secondary transition hover:border-brand-yellow/40 hover:text-brand-yellow"
                                                >
                                                    <Pencil size={16} />
                                                </button>

                                                <button
                                                    type="button"
                                                    onClick={() =>
                                                        handleToggleStatus(category)
                                                    }
                                                    title={
                                                        category.isActive
                                                            ? t('categories.actions.deactivate')
                                                            : t('categories.actions.reactivate')
                                                    }
                                                    className={`rounded-lg border border-white/10 p-2 transition ${
                                                        category.isActive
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
                                {t('categories.pagination.page', {
                                    page,
                                    totalPages: Math.max(totalPages, 1),
                                })}
                                <span className="mx-2">·</span>
                                {t('categories.pagination.total', {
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
                                    {t('categories.pagination.previous')}
                                </button>

                                <button
                                    type="button"
                                    onClick={handleNextPage}
                                    disabled={
                                        totalPages === 0 || page >= totalPages
                                    }
                                    className="inline-flex items-center gap-1 rounded-lg border border-white/10 px-3 py-2 text-sm text-text-primary transition hover:bg-white/5 disabled:cursor-not-allowed disabled:opacity-40"
                                >
                                    {t('categories.pagination.next')}
                                    <ChevronRight size={16} />
                                </button>
                            </div>
                        </div>
                    </>
                )}
            </div>

            {/* Create / Edit modal */}
            {isModalOpen && (
                <div
                    className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/75 p-4"
                    onMouseDown={(event) => {
                        if (event.target === event.currentTarget) {
                            closeModal()
                        }
                    }}
                >
                    <div className="my-auto w-full max-w-xl rounded-2xl border border-white/10 bg-surface shadow-2xl">
                        <div className="flex items-center justify-between border-b border-white/10 px-5 py-4">
                            <div>
                                <h2 className="text-lg font-bold text-text-primary">
                                    {isEditing
                                        ? t('categories.modal.editTitle')
                                        : t('categories.modal.createTitle')}
                                </h2>
                                <p className="mt-1 text-sm text-text-secondary">
                                    {isEditing
                                        ? t('categories.modal.editDescription')
                                        : t('categories.modal.createDescription')}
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
                            <div className="space-y-4 p-5">
                                {formError && (
                                    <div className="flex items-start gap-2 rounded-xl border border-red-500/20 bg-red-500/10 p-3 text-sm text-red-400">
                                        <AlertCircle
                                            size={17}
                                            className="mt-0.5 shrink-0"
                                        />
                                        <span>{formError}</span>
                                    </div>
                                )}

                                <div>
                                    <label className="mb-2 block text-sm font-medium text-text-primary">
                                        {t('categories.form.name')}
                                    </label>

                                    <input
                                        type="text"
                                        value={form.name}
                                        onChange={(event) =>
                                            setForm({
                                                name: event.target.value,
                                            })
                                        }
                                        placeholder={t('categories.form.namePlaceholder')}
                                        maxLength={100}
                                        required
                                        autoFocus
                                        className="w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none placeholder:text-text-secondary focus:border-brand-yellow"
                                    />
                                </div>
                            </div>

                            <div className="flex flex-col-reverse gap-2 border-t border-white/10 px-5 py-4 sm:flex-row sm:justify-end">
                                <button
                                    type="button"
                                    onClick={closeModal}
                                    disabled={saving}
                                    className="rounded-xl border border-white/10 px-4 py-2.5 text-sm font-medium text-text-primary transition hover:bg-white/5 disabled:opacity-50"
                                >
                                    {t('categories.actions.cancel')}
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
                                        ? t('categories.actions.save')
                                        : t('categories.actions.create')}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}
        </div>
    )
}

export default CategoriesPage
