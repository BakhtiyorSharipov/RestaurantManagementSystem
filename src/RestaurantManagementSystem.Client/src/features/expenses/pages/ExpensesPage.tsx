
import { useCallback, useMemo, useState } from 'react'
import {
    CalendarDays,
    Check,
    ChevronLeft,
    ChevronRight,
    CirclePlus,
    Edit2,
    Filter,
    Loader2,
    Plus,
    Receipt,
    RefreshCw,
    Search,
    Tag,
    Trash2,
    X,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import expenseApi from '../../../services/api/expenseApi'
import expenseCategoryApi from '../../../services/api/expenseCategoryApi'

import type {
    ExpenseDto,
    ExpenseCategoryDto,
    CreateExpenseRequest,
    CreateExpenseCategoryRequest,
    GetExpensesParams,
    UpdateExpenseRequest,
} from '../types/expense.types'

import type { PaginationResponse } from '../../../types/pagination.types'
import { getApiErrorMessage as getErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useLatestRequest } from '../../../hooks/useLatestRequest'
import { useDebouncedValue } from '../../../hooks/useDebouncedValue'

type Tab = 'expenses' | 'categories'
type CategoryStatus = 'all' | 'active' | 'inactive'

interface ExpenseFilters {
    search: string
    expenseCategoryId: string
    startDate: string
    endDate: string
    minAmount: string
    maxAmount: string
}

const PAGE_SIZE = 10

const emptyExpenseFilters: ExpenseFilters = {
    search: '',
    expenseCategoryId: '',
    startDate: '',
    endDate: '',
    minAmount: '',
    maxAmount: '',
}

const formatAmount = (amount: number, language: string): string => {
    return new Intl.NumberFormat(language, {
        style: 'currency',
        currency: 'TJS',
        maximumFractionDigits: 2,
    }).format(amount)
}

// yyyy-MM-dd in the device's local time, as the date input expects.
const localDateInput = (value: Date = new Date()): string => {
    const pad = (n: number) => String(n).padStart(2, '0')
    return `${value.getFullYear()}-${pad(value.getMonth() + 1)}-${pad(value.getDate())}`
}

const emptyExpenseForm = () => ({
    expenseCategoryId: '',
    amount: '',
    description: '',
    spentOn: localDateInput(),
})

const formatDate = (date: string, language: string): string => {
    return new Intl.DateTimeFormat(language, {
        year: 'numeric',
        month: 'short',
        day: '2-digit',
        hour: '2-digit',
        minute: '2-digit',
    }).format(new Date(date))
}

const ExpensesPage = () => {
    const { t, i18n } = useTranslation()

    const [activeTab, setActiveTab] = useState<Tab>('expenses')

    const [expenses, setExpenses] = useState<PaginationResponse<ExpenseDto> | null>(null)
    const [expensePage, setExpensePage] = useState(1)
    const [expenseFilters, setExpenseFilters] =
        useState<ExpenseFilters>(emptyExpenseFilters)
    const [appliedExpenseFilters, setAppliedExpenseFilters] =
        useState<ExpenseFilters>(emptyExpenseFilters)
    const [expensesLoading, setExpensesLoading] = useState(true)

    const [categories, setCategories] =
        useState<PaginationResponse<ExpenseCategoryDto> | null>(null)
    const [categoryPage, setCategoryPage] = useState(1)
    const [categorySearch, setCategorySearch] = useState('')
    // Search waits until typing pauses; only the newest answer may update each list.
    const debouncedCategorySearch = useDebouncedValue(categorySearch)
    const beginExpensesRequest = useLatestRequest()
    const beginCategoriesRequest = useLatestRequest()
    const [categoryStatus, setCategoryStatus] =
        useState<CategoryStatus>('all')
    const [categoriesLoading, setCategoriesLoading] = useState(true)

    const [activeCategories, setActiveCategories] =
        useState<ExpenseCategoryDto[]>([])

    const [expenseModalOpen, setExpenseModalOpen] = useState(false)
    const [categoryModalOpen, setCategoryModalOpen] = useState(false)
    const [editingCategory, setEditingCategory] =
        useState<ExpenseCategoryDto | null>(null)

    const [expenseForm, setExpenseForm] = useState(emptyExpenseForm)
    // Set while editing an existing expense; null when adding a new one.
    const [editingExpense, setEditingExpense] = useState<ExpenseDto | null>(null)
    // Creating a category from inside the expense form.
    const [newCategoryName, setNewCategoryName] = useState('')
    const [isAddingCategory, setIsAddingCategory] = useState(false)

    const [categoryForm, setCategoryForm] = useState({
        name: '',
    })

    const [submitting, setSubmitting] = useState(false)
    const [actionId, setActionId] = useState<string | null>(null)
    const [notification, setNotification] = useState<{
        type: 'success' | 'error'
        message: string
    } | null>(null)

    const language = i18n.language || 'tg'

    const notify = (type: 'success' | 'error', message: string) => {
        setNotification({ type, message })
    }

    const loadExpenses = useCallback(async () => {
        const isCurrent = beginExpensesRequest()
        setExpensesLoading(true)

        try {
            const params: GetExpensesParams = {
                page: expensePage,
                pageSize: PAGE_SIZE,
                search: appliedExpenseFilters.search.trim() || undefined,
                expenseCategoryId:
                    appliedExpenseFilters.expenseCategoryId || undefined,
                minAmount: appliedExpenseFilters.minAmount
                    ? Number(appliedExpenseFilters.minAmount)
                    : undefined,
                maxAmount: appliedExpenseFilters.maxAmount
                    ? Number(appliedExpenseFilters.maxAmount)
                    : undefined,
            }

            if (appliedExpenseFilters.startDate) {
                params.startDate = new Date(
                    `${appliedExpenseFilters.startDate}T00:00:00`,
                ).toISOString()
            }

            if (appliedExpenseFilters.endDate) {
                params.endDate = new Date(
                    `${appliedExpenseFilters.endDate}T23:59:59.999`,
                ).toISOString()
            }

            const response = await expenseApi.getExpenses(params)
            if (!isCurrent()) return
            setExpenses(response)
        } catch (error) {
            if (!isCurrent()) return

            notify(
                'error',
                getErrorMessage(
                    error,
                    t('expenses.errors.loadExpenses', {
                        defaultValue: 'Failed to load expenses.',
                    }),
                ),
            )
        } finally {
            if (isCurrent()) setExpensesLoading(false)
        }
    }, [expensePage, appliedExpenseFilters, t, beginExpensesRequest])

    const loadCategories = useCallback(async () => {
        const isCurrent = beginCategoriesRequest()
        setCategoriesLoading(true)

        try {
            const response = await expenseCategoryApi.getExpenseCategories({
                page: categoryPage,
                pageSize: PAGE_SIZE,
                search: debouncedCategorySearch.trim() || undefined,
                isActive:
                    categoryStatus === 'all'
                        ? undefined
                        : categoryStatus === 'active',
            })

            if (!isCurrent()) return
            setCategories(response)
        } catch (error) {
            if (!isCurrent()) return

            notify(
                'error',
                getErrorMessage(
                    error,
                    t('expenses.errors.loadCategories', {
                        defaultValue: 'Failed to load expense categories.',
                    }),
                ),
            )
        } finally {
            if (isCurrent()) setCategoriesLoading(false)
        }
    }, [categoryPage, debouncedCategorySearch, categoryStatus, t, beginCategoriesRequest])

    const loadActiveCategories = useCallback(async () => {
        try {
            const response = await expenseCategoryApi.getExpenseCategories({
                page: 1,
                pageSize: 100,
                isActive: true,
            })

            setActiveCategories(response.items)
        } catch (error) {
            notify(
                'error',
                getErrorMessage(
                    error,
                    t('expenses.errors.loadCategories', {
                        defaultValue: 'Failed to load expense categories.',
                    }),
                ),
            )
        }
    }, [t])

    useLoadEffect(loadExpenses)
    useLoadEffect(loadCategories)
    useLoadEffect(loadActiveCategories)

    const currentPageTotal = useMemo(() => {
        return expenses?.items.reduce(
            (total, expense) => total + expense.amount,
            0,
        ) ?? 0
    }, [expenses])

    const applyExpenseFilters = () => {
        if (
            expenseFilters.startDate &&
            expenseFilters.endDate &&
            expenseFilters.startDate > expenseFilters.endDate
        ) {
            notify(
                'error',
                t('expenses.errors.invalidDateRange', {
                    defaultValue: 'Start date cannot be after end date.',
                }),
            )
            return
        }

        if (
            expenseFilters.minAmount &&
            expenseFilters.maxAmount &&
            Number(expenseFilters.minAmount) > Number(expenseFilters.maxAmount)
        ) {
            notify(
                'error',
                t('expenses.errors.invalidAmountRange', {
                    defaultValue: 'Minimum amount cannot exceed maximum amount.',
                }),
            )
            return
        }

        setExpensePage(1)
        setAppliedExpenseFilters({ ...expenseFilters })
    }

    const resetExpenseFilters = () => {
        setExpenseFilters(emptyExpenseFilters)
        setExpensePage(1)
        setAppliedExpenseFilters(emptyExpenseFilters)
    }

    const openCreateExpenseModal = async () => {
        await loadActiveCategories()
        setEditingExpense(null)
        setExpenseForm(emptyExpenseForm())
        setIsAddingCategory(false)
        setExpenseModalOpen(true)
    }

    const openEditExpenseModal = async (expense: ExpenseDto) => {
        await loadActiveCategories()
        setEditingExpense(expense)
        setExpenseForm({
            expenseCategoryId: expense.expenseCategoryId,
            amount: String(expense.amount),
            description: expense.description ?? '',
            spentOn: localDateInput(new Date(expense.spentAt)),
        })
        setIsAddingCategory(false)
        setExpenseModalOpen(true)
    }

    const handleDeleteExpense = async (expense: ExpenseDto) => {
        if (!window.confirm(t('expenses.confirmDelete', {
            amount: formatAmount(expense.amount, language),
            category: expense.expenseCategoryName,
        }))) {
            return
        }

        setActionId(expense.id)

        try {
            await expenseApi.deleteExpense(expense.id)
            notify('success', t('expenses.messages.expenseDeleted'))
            await loadExpenses()
        } catch (error) {
            notify('error', getErrorMessage(error, t('expenses.errors.deleteExpense')))
        } finally {
            setActionId(null)
        }
    }

    // Adds a category without leaving the expense form, then selects it.
    const handleQuickAddCategory = async () => {
        const name = newCategoryName.trim()
        if (!name) return

        setSubmitting(true)

        try {
            const created = await expenseCategoryApi.createExpenseCategory({ name })
            await loadActiveCategories()
            setExpenseForm((current) => ({ ...current, expenseCategoryId: created.id }))
            setNewCategoryName('')
            setIsAddingCategory(false)
        } catch (error) {
            notify('error', getErrorMessage(error, t('expenses.errors.saveCategory', {
                defaultValue: 'Failed to save category.',
            })))
        } finally {
            setSubmitting(false)
        }
    }

    // The categories used most often in the loaded list, as one-tap buttons.
    const frequentCategories = useMemo(() => {
        const counts = new Map<string, number>()
        for (const expense of expenses?.items ?? []) {
            counts.set(expense.expenseCategoryId, (counts.get(expense.expenseCategoryId) ?? 0) + 1)
        }
        return activeCategories
            .filter((category) => counts.has(category.id))
            .sort((a, b) => (counts.get(b.id) ?? 0) - (counts.get(a.id) ?? 0))
            .slice(0, 5)
    }, [expenses, activeCategories])

    const handleCreateExpense = async (event: React.FormEvent<HTMLFormElement>) => {
        event.preventDefault()

        const amount = Number(expenseForm.amount)

        if (!expenseForm.expenseCategoryId || !Number.isFinite(amount) || amount <= 0) {
            notify(
                'error',
                t('expenses.errors.invalidExpense', {
                    defaultValue: 'Select a category and enter an amount greater than zero.',
                }),
            )
            return
        }

        const request: CreateExpenseRequest = {
            expenseCategoryId: expenseForm.expenseCategoryId,
            amount,
            description: expenseForm.description.trim() || null,
            spentOn: expenseForm.spentOn || null,
        }

        setSubmitting(true)

        try {
            if (editingExpense) {
                const update: UpdateExpenseRequest = {
                    ...request,
                    spentOn: expenseForm.spentOn || localDateInput(),
                }
                await expenseApi.updateExpense(editingExpense.id, update)
                notify('success', t('expenses.messages.expenseUpdated'))
            } else {
                await expenseApi.createExpense(request)
                notify(
                    'success',
                    t('expenses.messages.expenseCreated', {
                        defaultValue: 'Expense created successfully.',
                    }),
                )
            }

            setExpenseModalOpen(false)
            setEditingExpense(null)
            setExpenseForm(emptyExpenseForm())

            setExpensePage(1)
            setAppliedExpenseFilters({ ...appliedExpenseFilters })
            await loadExpenses()
        } catch (error) {
            notify(
                'error',
                getErrorMessage(
                    error,
                    t('expenses.errors.createExpense', {
                        defaultValue: 'Failed to create expense.',
                    }),
                ),
            )
        } finally {
            setSubmitting(false)
        }
    }

    const openCreateCategoryModal = () => {
        setEditingCategory(null)
        setCategoryForm({ name: '' })
        setCategoryModalOpen(true)
    }

    const openEditCategoryModal = (category: ExpenseCategoryDto) => {
        setEditingCategory(category)
        setCategoryForm({ name: category.name })
        setCategoryModalOpen(true)
    }

    const handleSaveCategory = async (event: React.FormEvent<HTMLFormElement>) => {
        event.preventDefault()

        const name = categoryForm.name.trim()

        if (!name) {
            notify(
                'error',
                t('expenses.errors.categoryNameRequired', {
                    defaultValue: 'Category name is required.',
                }),
            )
            return
        }

        const request: CreateExpenseCategoryRequest = { name }

        setSubmitting(true)

        try {
            if (editingCategory) {
                await expenseCategoryApi.updateExpenseCategory(
                    editingCategory.id,
                    request,
                )

                notify(
                    'success',
                    t('expenses.messages.categoryUpdated', {
                        defaultValue: 'Category updated successfully.',
                    }),
                )
            } else {
                await expenseCategoryApi.createExpenseCategory(request)

                notify(
                    'success',
                    t('expenses.messages.categoryCreated', {
                        defaultValue: 'Category created successfully.',
                    }),
                )
            }

            setCategoryModalOpen(false)
            setEditingCategory(null)
            setCategoryForm({ name: '' })

            await Promise.all([loadCategories(), loadActiveCategories()])
        } catch (error) {
            notify(
                'error',
                getErrorMessage(
                    error,
                    t('expenses.errors.saveCategory', {
                        defaultValue: 'Failed to save expense category.',
                    }),
                ),
            )
        } finally {
            setSubmitting(false)
        }
    }

    const handleToggleCategory = async (category: ExpenseCategoryDto) => {
        setActionId(category.id)

        try {
            if (category.isActive) {
                await expenseCategoryApi.deactivateExpenseCategory(category.id)

                notify(
                    'success',
                    t('expenses.messages.categoryDeactivated', {
                        defaultValue: 'Category deactivated.',
                    }),
                )
            } else {
                await expenseCategoryApi.reactivateExpenseCategory(category.id)

                notify(
                    'success',
                    t('expenses.messages.categoryReactivated', {
                        defaultValue: 'Category reactivated.',
                    }),
                )
            }

            await Promise.all([loadCategories(), loadActiveCategories()])
        } catch (error) {
            notify(
                'error',
                getErrorMessage(
                    error,
                    t('expenses.errors.updateCategoryStatus', {
                        defaultValue: 'Failed to update category status.',
                    }),
                ),
            )
        } finally {
            setActionId(null)
        }
    }

    const inputClass =
        'w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none transition placeholder:text-muted-foreground focus:border-primary'

    const selectClass =
        'w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary'

    const primaryButtonClass =
        'inline-flex items-center justify-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground transition hover:opacity-90 disabled:cursor-not-allowed disabled:opacity-50'

    const secondaryButtonClass =
        'inline-flex items-center justify-center gap-2 rounded-lg border border-border px-4 py-2.5 text-sm font-medium text-foreground transition hover:bg-muted disabled:cursor-not-allowed disabled:opacity-50'

    const renderPagination = (
        page: number,
        totalPages: number,
        onPageChange: (page: number) => void,
    ) => {
        if (totalPages <= 1) return null

        return (
            <div className="flex items-center justify-between border-t border-border px-4 py-3">
                <p className="text-sm text-muted-foreground">
                    {t('common.page', { defaultValue: 'Page' })}{' '}
                    <span className="font-medium text-foreground">{page}</span>{' '}
                    {t('common.of', { defaultValue: 'of' })}{' '}
                    <span className="font-medium text-foreground">{totalPages}</span>
                </p>

                <div className="flex items-center gap-2">
                    <button
                        type="button"
                        onClick={() => onPageChange(page - 1)}
                        disabled={page <= 1}
                        className={secondaryButtonClass}
                    >
                        <ChevronLeft size={16} />
                        {t('common.previous', { defaultValue: 'Previous' })}
                    </button>

                    <button
                        type="button"
                        onClick={() => onPageChange(page + 1)}
                        disabled={page >= totalPages}
                        className={secondaryButtonClass}
                    >
                        {t('common.next', { defaultValue: 'Next' })}
                        <ChevronRight size={16} />
                    </button>
                </div>
            </div>
        )
    }

    return (
        <div className="space-y-6">
            {/* Page heading */}
            <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
                <div>
                    <h1 className="text-2xl font-bold text-foreground">
                        {t('expenses.title', { defaultValue: 'Expenses' })}
                    </h1>
                    <p className="mt-1 text-sm text-muted-foreground">
                        {t('expenses.subtitle', {
                            defaultValue: 'Manage restaurant expenses and their categories.',
                        })}
                    </p>
                </div>

                <button
                    type="button"
                    onClick={() => {
                        if (activeTab === 'expenses') {
                            void openCreateExpenseModal()
                        } else {
                            openCreateCategoryModal()
                        }
                    }}
                    className={primaryButtonClass}
                >
                    <Plus size={18} />
                    {activeTab === 'expenses'
                        ? t('expenses.addExpense', { defaultValue: 'Add expense' })
                        : t('expenses.addCategory', { defaultValue: 'Add category' })}
                </button>
            </div>

            {/* Notification */}
            {notification && (
                <div
                    className={`flex items-start justify-between gap-3 rounded-lg border px-4 py-3 text-sm ${
                        notification.type === 'success'
                            ? 'border-green-500/30 bg-green-500/10 text-green-600'
                            : 'border-red-500/30 bg-red-500/10 text-red-500'
                    }`}
                >
                    <p>{notification.message}</p>
                    <button
                        type="button"
                        onClick={() => setNotification(null)}
                        className="shrink-0"
                        aria-label={t('common.close', { defaultValue: 'Close' })}
                    >
                        <X size={16} />
                    </button>
                </div>
            )}

            {/* Tabs */}
            <div className="flex gap-2 border-b border-border">
                <button
                    type="button"
                    onClick={() => setActiveTab('expenses')}
                    className={`inline-flex items-center gap-2 border-b-2 px-4 py-3 text-sm font-medium transition ${
                        activeTab === 'expenses'
                            ? 'border-primary text-primary'
                            : 'border-transparent text-muted-foreground hover:text-foreground'
                    }`}
                >
                    <Receipt size={17} />
                    {t('expenses.tabs.expenses', { defaultValue: 'Expenses' })}
                </button>

                <button
                    type="button"
                    onClick={() => setActiveTab('categories')}
                    className={`inline-flex items-center gap-2 border-b-2 px-4 py-3 text-sm font-medium transition ${
                        activeTab === 'categories'
                            ? 'border-primary text-primary'
                            : 'border-transparent text-muted-foreground hover:text-foreground'
                    }`}
                >
                    <Tag size={17} />
                    {t('expenses.tabs.categories', {
                        defaultValue: 'Expense categories',
                    })}
                </button>
            </div>

            {/* Expenses tab */}
            {activeTab === 'expenses' && (
                <div className="space-y-5">
                    {/* Current page summary */}
                    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                        <div className="rounded-xl border border-border bg-card p-5">
                            <p className="text-sm text-muted-foreground">
                                {t('expenses.currentPageTotal', {
                                    defaultValue: 'Current page total',
                                })}
                            </p>
                            <p className="mt-2 text-2xl font-bold text-foreground">
                                {formatAmount(currentPageTotal, language)}
                            </p>
                            <p className="mt-1 text-xs text-muted-foreground">
                                {t('expenses.currentPageTotalHint', {
                                    defaultValue: 'Sum of expenses displayed on this page.',
                                })}
                            </p>
                        </div>

                        <div className="rounded-xl border border-border bg-card p-5">
                            <p className="text-sm text-muted-foreground">
                                {t('expenses.totalRecords', {
                                    defaultValue: 'Matching expenses',
                                })}
                            </p>
                            <p className="mt-2 text-2xl font-bold text-foreground">
                                {expenses?.totalCount ?? 0}
                            </p>
                            <p className="mt-1 text-xs text-muted-foreground">
                                {t('expenses.recordsHint', {
                                    defaultValue: 'Records matching the selected filters.',
                                })}
                            </p>
                        </div>
                    </div>

                    {/* Filters */}
                    <div className="rounded-xl border border-border bg-card p-4">
                        <div className="mb-4 flex items-center gap-2">
                            <Filter size={17} className="text-muted-foreground" />
                            <h2 className="font-semibold text-foreground">
                                {t('common.filters', { defaultValue: 'Filters' })}
                            </h2>
                        </div>

                        <div className="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3">
                            <div>
                                <label className="mb-1.5 block text-sm text-muted-foreground">
                                    {t('common.search', { defaultValue: 'Search' })}
                                </label>
                                <div className="relative">
                                    <Search
                                        size={17}
                                        className="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground"
                                    />
                                    <input
                                        value={expenseFilters.search}
                                        onChange={(event) =>
                                            setExpenseFilters((current) => ({
                                                ...current,
                                                search: event.target.value,
                                            }))
                                        }
                                        onKeyDown={(event) => {
                                            if (event.key === 'Enter') applyExpenseFilters()
                                        }}
                                        placeholder={t('expenses.searchPlaceholder', {
                                            defaultValue: 'Search description or category...',
                                        })}
                                        className={`${inputClass} pl-9`}
                                    />
                                </div>
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm text-muted-foreground">
                                    {t('expenses.category', { defaultValue: 'Category' })}
                                </label>
                                <select
                                    value={expenseFilters.expenseCategoryId}
                                    onChange={(event) =>
                                        setExpenseFilters((current) => ({
                                            ...current,
                                            expenseCategoryId: event.target.value,
                                        }))
                                    }
                                    className={selectClass}
                                >
                                    <option value="">
                                        {t('expenses.allCategories', {
                                            defaultValue: 'All categories',
                                        })}
                                    </option>
                                    {activeCategories.map((category) => (
                                        <option key={category.id} value={category.id}>
                                            {category.name}
                                        </option>
                                    ))}
                                </select>
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm text-muted-foreground">
                                    {t('expenses.startDate', { defaultValue: 'Start date' })}
                                </label>
                                <div className="relative">
                                    <CalendarDays
                                        size={17}
                                        className="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground"
                                    />
                                    <input
                                        type="date"
                                        value={expenseFilters.startDate}
                                        onChange={(event) =>
                                            setExpenseFilters((current) => ({
                                                ...current,
                                                startDate: event.target.value,
                                            }))
                                        }
                                        className={`${inputClass} pl-9`}
                                    />
                                </div>
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm text-muted-foreground">
                                    {t('expenses.endDate', { defaultValue: 'End date' })}
                                </label>
                                <div className="relative">
                                    <CalendarDays
                                        size={17}
                                        className="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground"
                                    />
                                    <input
                                        type="date"
                                        value={expenseFilters.endDate}
                                        onChange={(event) =>
                                            setExpenseFilters((current) => ({
                                                ...current,
                                                endDate: event.target.value,
                                            }))
                                        }
                                        className={`${inputClass} pl-9`}
                                    />
                                </div>
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm text-muted-foreground">
                                    {t('expenses.minAmount', {
                                        defaultValue: 'Minimum amount',
                                    })}
                                </label>
                                <input
                                    type="number"
                                    min="0"
                                    step="0.01"
                                    value={expenseFilters.minAmount}
                                    onChange={(event) =>
                                        setExpenseFilters((current) => ({
                                            ...current,
                                            minAmount: event.target.value,
                                        }))
                                    }
                                    placeholder="0.00"
                                    className={inputClass}
                                />
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm text-muted-foreground">
                                    {t('expenses.maxAmount', {
                                        defaultValue: 'Maximum amount',
                                    })}
                                </label>
                                <input
                                    type="number"
                                    min="0"
                                    step="0.01"
                                    value={expenseFilters.maxAmount}
                                    onChange={(event) =>
                                        setExpenseFilters((current) => ({
                                            ...current,
                                            maxAmount: event.target.value,
                                        }))
                                    }
                                    placeholder="0.00"
                                    className={inputClass}
                                />
                            </div>
                        </div>

                        <div className="mt-4 flex flex-wrap justify-end gap-2">
                            <button
                                type="button"
                                onClick={resetExpenseFilters}
                                className={secondaryButtonClass}
                            >
                                <RefreshCw size={16} />
                                {t('common.reset', { defaultValue: 'Reset' })}
                            </button>

                            <button
                                type="button"
                                onClick={applyExpenseFilters}
                                className={primaryButtonClass}
                            >
                                <Search size={16} />
                                {t('common.apply', { defaultValue: 'Apply filters' })}
                            </button>
                        </div>
                    </div>

                    {/* Expenses table */}
                    <div className="overflow-hidden rounded-xl border border-border bg-card">
                        <div className="flex items-center justify-between border-b border-border px-4 py-4">
                            <h2 className="font-semibold text-foreground">
                                {t('expenses.listTitle', {
                                    defaultValue: 'Expense history',
                                })}
                            </h2>

                            <button
                                type="button"
                                onClick={() => void loadExpenses()}
                                disabled={expensesLoading}
                                className="rounded-lg p-2 text-muted-foreground transition hover:bg-muted hover:text-foreground disabled:opacity-50"
                                title={t('common.refresh', { defaultValue: 'Refresh' })}
                            >
                                <RefreshCw
                                    size={17}
                                    className={expensesLoading ? 'animate-spin' : ''}
                                />
                            </button>
                        </div>

                        {expensesLoading ? (
                            <div className="flex min-h-52 items-center justify-center gap-2 text-sm text-muted-foreground">
                                <Loader2 size={20} className="animate-spin" />
                                {t('common.loading', { defaultValue: 'Loading...' })}
                            </div>
                        ) : expenses?.items.length ? (
                            <>
                                <div className="overflow-x-auto">
                                    <table className="w-full min-w-[720px] text-left text-sm">
                                        <thead className="bg-muted/40 text-xs uppercase text-muted-foreground">
                                        <tr>
                                            <th className="px-4 py-3 font-medium">
                                                {t('expenses.category', {
                                                    defaultValue: 'Category',
                                                })}
                                            </th>
                                            <th className="px-4 py-3 font-medium">
                                                {t('expenses.description', {
                                                    defaultValue: 'Description',
                                                })}
                                            </th>
                                            <th className="px-4 py-3 text-right font-medium">
                                                {t('expenses.amount', {
                                                    defaultValue: 'Amount',
                                                })}
                                            </th>
                                            <th className="px-4 py-3 font-medium">
                                                {t('expenses.spentOn')}
                                            </th>
                                            <th className="px-4 py-3 text-right font-medium">
                                                {t('common.actions')}
                                            </th>
                                        </tr>
                                        </thead>

                                        <tbody className="divide-y divide-border">
                                        {expenses.items.map((expense) => (
                                            <tr
                                                key={expense.id}
                                                className="transition hover:bg-muted/30"
                                            >
                                                <td className="px-4 py-4 font-medium text-foreground">
                                                    {expense.expenseCategoryName}
                                                </td>
                                                <td className="max-w-xs px-4 py-4 text-muted-foreground">
                                                    {expense.description || '—'}
                                                </td>
                                                <td className="px-4 py-4 text-right font-semibold text-foreground">
                                                    {formatAmount(expense.amount, language)}
                                                </td>
                                                <td className="whitespace-nowrap px-4 py-4 text-muted-foreground">
                                                    {formatDate(expense.spentAt, language)}
                                                </td>
                                                <td className="px-4 py-2 text-right">
                                                    <div className="flex justify-end gap-1">
                                                        <button
                                                            type="button"
                                                            onClick={() => void openEditExpenseModal(expense)}
                                                            disabled={actionId === expense.id}
                                                            className="rounded-lg p-3 text-muted-foreground hover:bg-muted hover:text-foreground disabled:opacity-50"
                                                            aria-label={t('common.edit')}
                                                        >
                                                            <Edit2 size={16} />
                                                        </button>
                                                        <button
                                                            type="button"
                                                            onClick={() => void handleDeleteExpense(expense)}
                                                            disabled={actionId === expense.id}
                                                            className="rounded-lg p-3 text-muted-foreground hover:bg-red-500/10 hover:text-red-500 disabled:opacity-50"
                                                            aria-label={t('common.delete')}
                                                        >
                                                            <Trash2 size={16} />
                                                        </button>
                                                    </div>
                                                </td>
                                            </tr>
                                        ))}
                                        </tbody>
                                    </table>
                                </div>

                                {renderPagination(
                                    expenses.page,
                                    expenses.totalPages,
                                    setExpensePage,
                                )}
                            </>
                        ) : (
                            <div className="flex min-h-52 flex-col items-center justify-center px-4 text-center">
                                <Receipt
                                    size={32}
                                    className="mb-3 text-muted-foreground"
                                />
                                <p className="font-medium text-foreground">
                                    {t('expenses.emptyTitle', {
                                        defaultValue: 'No expenses found',
                                    })}
                                </p>
                                <p className="mt-1 text-sm text-muted-foreground">
                                    {t('expenses.emptyDescription', {
                                        defaultValue: 'Create an expense or change your filters.',
                                    })}
                                </p>
                            </div>
                        )}
                    </div>
                </div>
            )}

            {/* Expense categories tab */}
            {activeTab === 'categories' && (
                <div className="space-y-5">
                    <div className="rounded-xl border border-border bg-card p-4">
                        <div className="flex flex-col gap-3 sm:flex-row">
                            <div className="relative flex-1">
                                <Search
                                    size={17}
                                    className="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground"
                                />
                                <input
                                    value={categorySearch}
                                    onChange={(event) => {
                                        setCategorySearch(event.target.value)
                                        setCategoryPage(1)
                                    }}
                                    placeholder={t('expenses.categorySearchPlaceholder', {
                                        defaultValue: 'Search categories...',
                                    })}
                                    className={`${inputClass} pl-9`}
                                />
                            </div>

                            <select
                                value={categoryStatus}
                                onChange={(event) => {
                                    setCategoryStatus(event.target.value as CategoryStatus)
                                    setCategoryPage(1)
                                }}
                                className={`${selectClass} sm:w-48`}
                            >
                                <option value="all">
                                    {t('common.allStatuses', {
                                        defaultValue: 'All statuses',
                                    })}
                                </option>
                                <option value="active">
                                    {t('common.active', { defaultValue: 'Active' })}
                                </option>
                                <option value="inactive">
                                    {t('common.inactive', { defaultValue: 'Inactive' })}
                                </option>
                            </select>
                        </div>
                    </div>

                    <div className="overflow-hidden rounded-xl border border-border bg-card">
                        <div className="flex items-center justify-between border-b border-border px-4 py-4">
                            <div>
                                <h2 className="font-semibold text-foreground">
                                    {t('expenses.categoriesTitle', {
                                        defaultValue: 'Expense categories',
                                    })}
                                </h2>
                                <p className="mt-1 text-xs text-muted-foreground">
                                    {categories?.totalCount ?? 0}{' '}
                                    {t('expenses.categoriesFound', {
                                        defaultValue: 'categories found',
                                    })}
                                </p>
                            </div>

                            <button
                                type="button"
                                onClick={() => void loadCategories()}
                                disabled={categoriesLoading}
                                className="rounded-lg p-2 text-muted-foreground transition hover:bg-muted hover:text-foreground disabled:opacity-50"
                                title={t('common.refresh', { defaultValue: 'Refresh' })}
                            >
                                <RefreshCw
                                    size={17}
                                    className={categoriesLoading ? 'animate-spin' : ''}
                                />
                            </button>
                        </div>

                        {categoriesLoading ? (
                            <div className="flex min-h-52 items-center justify-center gap-2 text-sm text-muted-foreground">
                                <Loader2 size={20} className="animate-spin" />
                                {t('common.loading', { defaultValue: 'Loading...' })}
                            </div>
                        ) : categories?.items.length ? (
                            <>
                                <div className="overflow-x-auto">
                                    <table className="w-full min-w-[600px] text-left text-sm">
                                        <thead className="bg-muted/40 text-xs uppercase text-muted-foreground">
                                        <tr>
                                            <th className="px-4 py-3 font-medium">
                                                {t('common.name', { defaultValue: 'Name' })}
                                            </th>
                                            <th className="px-4 py-3 font-medium">
                                                {t('common.status', {
                                                    defaultValue: 'Status',
                                                })}
                                            </th>
                                            <th className="px-4 py-3 font-medium">
                                                {t('common.createdAt', {
                                                    defaultValue: 'Created at',
                                                })}
                                            </th>
                                            <th className="px-4 py-3 text-right font-medium">
                                                {t('common.actions', {
                                                    defaultValue: 'Actions',
                                                })}
                                            </th>
                                        </tr>
                                        </thead>

                                        <tbody className="divide-y divide-border">
                                        {categories.items.map((category) => (
                                            <tr
                                                key={category.id}
                                                className="transition hover:bg-muted/30"
                                            >
                                                <td className="px-4 py-4 font-medium text-foreground">
                                                    {category.name}
                                                </td>
                                                <td className="px-4 py-4">
                                                        <span
                                                            className={`inline-flex rounded-full px-2.5 py-1 text-xs font-medium ${
                                                                category.isActive
                                                                    ? 'bg-green-500/10 text-green-600'
                                                                    : 'bg-muted text-muted-foreground'
                                                            }`}
                                                        >
                                                            {category.isActive
                                                                ? t('common.active', {
                                                                    defaultValue: 'Active',
                                                                })
                                                                : t('common.inactive', {
                                                                    defaultValue: 'Inactive',
                                                                })}
                                                        </span>
                                                </td>
                                                <td className="whitespace-nowrap px-4 py-4 text-muted-foreground">
                                                    {formatDate(category.createdAt, language)}
                                                </td>
                                                <td className="px-4 py-4">
                                                    <div className="flex items-center justify-end gap-2">
                                                        <button
                                                            type="button"
                                                            onClick={() =>
                                                                openEditCategoryModal(category)
                                                            }
                                                            className="rounded-lg p-2 text-muted-foreground transition hover:bg-muted hover:text-foreground"
                                                            title={t('common.edit', {
                                                                defaultValue: 'Edit',
                                                            })}
                                                        >
                                                            <Edit2 size={16} />
                                                        </button>

                                                        <button
                                                            type="button"
                                                            onClick={() =>
                                                                void handleToggleCategory(category)
                                                            }
                                                            disabled={actionId === category.id}
                                                            className={`rounded-lg p-2 transition disabled:opacity-50 ${
                                                                category.isActive
                                                                    ? 'text-red-500 hover:bg-red-500/10'
                                                                    : 'text-green-600 hover:bg-green-500/10'
                                                            }`}
                                                            title={
                                                                category.isActive
                                                                    ? t('common.deactivate', {
                                                                        defaultValue: 'Deactivate',
                                                                    })
                                                                    : t('common.activate', {
                                                                        defaultValue: 'Activate',
                                                                    })
                                                            }
                                                        >
                                                            {actionId === category.id ? (
                                                                <Loader2
                                                                    size={16}
                                                                    className="animate-spin"
                                                                />
                                                            ) : category.isActive ? (
                                                                <X size={16} />
                                                            ) : (
                                                                <Check size={16} />
                                                            )}
                                                        </button>
                                                    </div>
                                                </td>
                                            </tr>
                                        ))}
                                        </tbody>
                                    </table>
                                </div>

                                {renderPagination(
                                    categories.page,
                                    categories.totalPages,
                                    setCategoryPage,
                                )}
                            </>
                        ) : (
                            <div className="flex min-h-52 flex-col items-center justify-center px-4 text-center">
                                <Tag
                                    size={32}
                                    className="mb-3 text-muted-foreground"
                                />
                                <p className="font-medium text-foreground">
                                    {t('expenses.noCategoriesTitle', {
                                        defaultValue: 'No categories found',
                                    })}
                                </p>
                                <p className="mt-1 text-sm text-muted-foreground">
                                    {t('expenses.noCategoriesDescription', {
                                        defaultValue: 'Create an expense category to get started.',
                                    })}
                                </p>
                            </div>
                        )}
                    </div>
                </div>
            )}

            {/* Create expense modal */}
            {expenseModalOpen && (
                <div className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/75 p-4">
                    <div className="my-auto w-full max-w-lg rounded-xl border border-border bg-surface shadow-2xl">
                        <div className="flex items-center justify-between border-b border-border px-5 py-4">
                            <h2 className="text-lg font-semibold text-foreground">
                                {editingExpense
                                    ? t('expenses.editExpense')
                                    : t('expenses.addExpense', { defaultValue: 'Add expense' })}
                            </h2>
                            <button
                                type="button"
                                onClick={() => setExpenseModalOpen(false)}
                                className="rounded-lg p-2 text-muted-foreground hover:bg-muted hover:text-foreground"
                            >
                                <X size={18} />
                            </button>
                        </div>

                        <form onSubmit={handleCreateExpense} className="space-y-4 p-5">
                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('expenses.category', {
                                        defaultValue: 'Category',
                                    })} *
                                </label>
                                <select
                                    required
                                    value={expenseForm.expenseCategoryId}
                                    onChange={(event) =>
                                        setExpenseForm((current) => ({
                                            ...current,
                                            expenseCategoryId: event.target.value,
                                        }))
                                    }
                                    className={selectClass}
                                >
                                    <option value="">
                                        {t('expenses.selectCategory', {
                                            defaultValue: 'Select a category',
                                        })}
                                    </option>
                                    {activeCategories.map((category) => (
                                        <option key={category.id} value={category.id}>
                                            {category.name}
                                        </option>
                                    ))}
                                </select>

                                {frequentCategories.length > 0 && (
                                    <div className="mt-2 flex flex-wrap gap-2">
                                        {frequentCategories.map((category) => (
                                            <button
                                                key={category.id}
                                                type="button"
                                                onClick={() =>
                                                    setExpenseForm((current) => ({
                                                        ...current,
                                                        expenseCategoryId: category.id,
                                                    }))
                                                }
                                                className={`min-h-10 rounded-full border px-3 text-sm transition ${
                                                    expenseForm.expenseCategoryId === category.id
                                                        ? 'border-primary bg-primary/10 text-primary'
                                                        : 'border-border text-muted-foreground hover:bg-muted'
                                                }`}
                                            >
                                                {category.name}
                                            </button>
                                        ))}
                                    </div>
                                )}

                                {isAddingCategory ? (
                                    <div className="mt-2 flex gap-2">
                                        <input
                                            type="text"
                                            value={newCategoryName}
                                            onChange={(event) => setNewCategoryName(event.target.value)}
                                            maxLength={100}
                                            autoFocus
                                            placeholder={t('expenses.newCategoryPlaceholder')}
                                            className={inputClass}
                                        />
                                        <button
                                            type="button"
                                            onClick={() => void handleQuickAddCategory()}
                                            disabled={submitting || !newCategoryName.trim()}
                                            className={primaryButtonClass}
                                        >
                                            <Plus size={16} />
                                        </button>
                                    </div>
                                ) : (
                                    <button
                                        type="button"
                                        onClick={() => setIsAddingCategory(true)}
                                        className="mt-2 inline-flex min-h-10 items-center gap-1 text-sm font-semibold text-primary hover:underline"
                                    >
                                        <Plus size={14} />
                                        {t('expenses.newCategoryInline')}
                                    </button>
                                )}
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('expenses.spentOn')} *
                                </label>
                                <input
                                    required
                                    type="date"
                                    value={expenseForm.spentOn}
                                    max={localDateInput()}
                                    onChange={(event) =>
                                        setExpenseForm((current) => ({
                                            ...current,
                                            spentOn: event.target.value,
                                        }))
                                    }
                                    className={inputClass}
                                />
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('expenses.amount', {
                                        defaultValue: 'Amount',
                                    })} *
                                </label>
                                <input
                                    required
                                    type="number"
                                    min="0.01"
                                    step="0.01"
                                    value={expenseForm.amount}
                                    onChange={(event) =>
                                        setExpenseForm((current) => ({
                                            ...current,
                                            amount: event.target.value,
                                        }))
                                    }
                                    placeholder="0.00"
                                    className={inputClass}
                                />
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('expenses.description', {
                                        defaultValue: 'Description',
                                    })}
                                </label>
                                <textarea
                                    rows={3}
                                    value={expenseForm.description}
                                    onChange={(event) =>
                                        setExpenseForm((current) => ({
                                            ...current,
                                            description: event.target.value,
                                        }))
                                    }
                                    placeholder={t('expenses.descriptionPlaceholder', {
                                        defaultValue: 'Optional expense details...',
                                    })}
                                    className={`${inputClass} resize-y`}
                                />
                            </div>

                            <div className="flex justify-end gap-2 border-t border-border pt-4">
                                <button
                                    type="button"
                                    onClick={() => setExpenseModalOpen(false)}
                                    className={secondaryButtonClass}
                                    disabled={submitting}
                                >
                                    {t('common.cancel', { defaultValue: 'Cancel' })}
                                </button>

                                <button
                                    type="submit"
                                    disabled={
                                        submitting ||
                                        activeCategories.length === 0
                                    }
                                    className={primaryButtonClass}
                                >
                                    {submitting ? (
                                        <Loader2 size={16} className="animate-spin" />
                                    ) : (
                                        <Plus size={16} />
                                    )}
                                    {t('common.save', { defaultValue: 'Save' })}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}

            {/* Create / edit expense category modal */}
            {categoryModalOpen && (
                <div className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/75 p-4">
                    <div className="my-auto w-full max-w-lg rounded-xl border border-border bg-surface shadow-2xl">
                        <div className="flex items-center justify-between border-b border-border px-5 py-4">
                            <h2 className="text-lg font-semibold text-foreground">
                                {editingCategory
                                    ? t('expenses.editCategory', {
                                        defaultValue: 'Edit category',
                                    })
                                    : t('expenses.addCategory', {
                                        defaultValue: 'Add category',
                                    })}
                            </h2>
                            <button
                                type="button"
                                onClick={() => setCategoryModalOpen(false)}
                                className="rounded-lg p-2 text-muted-foreground hover:bg-muted hover:text-foreground"
                            >
                                <X size={18} />
                            </button>
                        </div>

                        <form onSubmit={handleSaveCategory} className="space-y-4 p-5">
                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('common.name', { defaultValue: 'Name' })} *
                                </label>
                                <input
                                    required
                                    maxLength={100}
                                    value={categoryForm.name}
                                    onChange={(event) =>
                                        setCategoryForm({ name: event.target.value })
                                    }
                                    placeholder={t('expenses.categoryNamePlaceholder', {
                                        defaultValue: 'Enter category name',
                                    })}
                                    className={inputClass}
                                />
                            </div>

                            <div className="flex justify-end gap-2 border-t border-border pt-4">
                                <button
                                    type="button"
                                    onClick={() => setCategoryModalOpen(false)}
                                    className={secondaryButtonClass}
                                    disabled={submitting}
                                >
                                    {t('common.cancel', { defaultValue: 'Cancel' })}
                                </button>

                                <button
                                    type="submit"
                                    disabled={submitting}
                                    className={primaryButtonClass}
                                >
                                    {submitting ? (
                                        <Loader2 size={16} className="animate-spin" />
                                    ) : (
                                        <CirclePlus size={16} />
                                    )}
                                    {t('common.save', { defaultValue: 'Save' })}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}
        </div>
    )
}

export default ExpensesPage
