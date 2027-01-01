
import { useCallback, useState, type FormEvent } from 'react'
import {
    Search,
    Plus,
    Pencil,
    RefreshCw,
    ChevronLeft,
    ChevronRight,
    X,
    Users,
    ShieldCheck,
    UserCheck,
    UserX,
    KeyRound,
    Loader2,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'

import { useAuth } from '../../../app/providers/AuthProvider'
import employeeApi from '../../../services/api/employeeApi'

import {
    EmployeeRoleValue,
    type EmployeeDto,
    type EmployeeRole,
    type EmployeeRoleName,
    type CreateEmployeeRequest,
    type UpdateEmployeeRequest,
} from '../types/employee.types'
import { getApiErrorMessage as getErrorMessage } from '../../../utils/apiError'
import { useLoadEffect } from '../../../hooks/useLoadEffect'
import { useDebouncedValue } from '../../../hooks/useDebouncedValue'
import { useLatestRequest } from '../../../hooks/useLatestRequest'

const PAGE_SIZE = 10

type StatusFilter = 'all' | 'active' | 'inactive'

interface EmployeeForm {
    username: string
    fullName: string
    password: string
    role: EmployeeRoleName
}

const INITIAL_FORM: EmployeeForm = {
    username: '',
    fullName: '',
    password: '',
    role: 'Cashier',
}

const getRoleValue = (role: EmployeeRoleName): EmployeeRole =>
    EmployeeRoleValue[role]

export default function EmployeesPage() {
    const { t } = useTranslation()
    const { employee: currentEmployee } = useAuth()

    const isSystemAdmin = currentEmployee?.role === 'SystemAdmin'

    const [employees, setEmployees] = useState<EmployeeDto[]>([])
    const [totalCount, setTotalCount] = useState(0)
    const [totalPages, setTotalPages] = useState(0)

    const [page, setPage] = useState(1)
    const [search, setSearch] = useState('')
    // Search waits until typing pauses, and only the newest answer may update the list.
    const debouncedSearch = useDebouncedValue(search)
    const beginRequest = useLatestRequest()
    const [roleFilter, setRoleFilter] = useState('')
    const [statusFilter, setStatusFilter] = useState<StatusFilter>('active')

    const [loading, setLoading] = useState(true)
    const [error, setError] = useState('')

    const [isModalOpen, setIsModalOpen] = useState(false)
    const [editingEmployee, setEditingEmployee] = useState<EmployeeDto | null>(null)
    const [form, setForm] = useState<EmployeeForm>(INITIAL_FORM)
    const [formError, setFormError] = useState('')
    const [saving, setSaving] = useState(false)

    const [resetTarget, setResetTarget] = useState<EmployeeDto | null>(null)
    const [newPassword, setNewPassword] = useState('')
    const [resetError, setResetError] = useState('')
    const [resetting, setResetting] = useState(false)

    const [actionEmployeeId, setActionEmployeeId] = useState<string | null>(null)

    const loadEmployees = useCallback(async () => {
        const isCurrent = beginRequest()
        setLoading(true)
        setError('')

        try {
            const response = await employeeApi.getEmployees({
                page,
                pageSize: PAGE_SIZE,
                search: debouncedSearch.trim() || undefined,
                role: roleFilter
                    ? getRoleValue(roleFilter as EmployeeRoleName)
                    : undefined,
                isActive:
                    statusFilter === 'all'
                        ? undefined
                        : statusFilter === 'active',
            })

            if (!isCurrent()) return

            setEmployees(response.items)
            setTotalCount(response.totalCount)
            setTotalPages(response.totalPages)
        } catch (err) {
            if (!isCurrent()) return

            setError(
                getErrorMessage(err, t('employees.errors.load')),
            )
        } finally {
            if (isCurrent()) setLoading(false)
        }
    }, [page, debouncedSearch, roleFilter, statusFilter, t, beginRequest])

    useLoadEffect(loadEmployees)

    const openCreateModal = () => {
        setEditingEmployee(null)
        setForm({
            ...INITIAL_FORM,
            role: isSystemAdmin ? 'Admin' : 'Cashier',
        })
        setFormError('')
        setIsModalOpen(true)
    }

    const openEditModal = (employee: EmployeeDto) => {
        setEditingEmployee(employee)
        setForm({
            username: employee.username,
            fullName: employee.fullName,
            password: '',
            role: employee.role,
        })
        setFormError('')
        setIsModalOpen(true)
    }

    const closeModal = () => {
        if (saving) return

        setIsModalOpen(false)
        setEditingEmployee(null)
        setForm(INITIAL_FORM)
        setFormError('')
    }

    const handleSave = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault()
        setFormError('')

        if (!form.username.trim() || !form.fullName.trim()) {
            setFormError(t('employees.errors.requiredFields'))
            return
        }

        if (!editingEmployee && !form.password.trim()) {
            setFormError(t('employees.errors.passwordRequired'))
            return
        }

        if (!editingEmployee && form.password.length < 8) {
            setFormError(t('employees.errors.passwordLength'))
            return
        }

        setSaving(true)

        try {
            if (editingEmployee) {
                const updateRequest: UpdateEmployeeRequest = {
                    username: form.username.trim(),
                    fullName: form.fullName.trim(),
                }

                await employeeApi.updateEmployee(
                    editingEmployee.id,
                    updateRequest,
                )

                if (
                    isSystemAdmin &&
                    editingEmployee.role !== form.role
                ) {
                    await employeeApi.changeEmployeeRole(
                        editingEmployee.id,
                        { role: getRoleValue(form.role) },
                    )
                }
            } else {
                const createRequest: CreateEmployeeRequest = {
                    username: form.username.trim(),
                    fullName: form.fullName.trim(),
                    password: form.password,
                    role: getRoleValue(form.role),
                }

                await employeeApi.createEmployee(createRequest)
            }

            closeModal()
            await loadEmployees()
        } catch (err) {
            setFormError(
                getErrorMessage(err, t('employees.errors.save')),
            )
        } finally {
            setSaving(false)
        }
    }

    const handleToggleStatus = async (target: EmployeeDto) => {
        const action = target.isActive
            ? t('employees.actions.deactivate')
            : t('employees.actions.reactivate')

        const confirmed = window.confirm(
            t('employees.confirmStatusChange', {
                action,
                name: target.fullName,
            }),
        )

        if (!confirmed) return

        setActionEmployeeId(target.id)

        try {
            if (target.isActive) {
                await employeeApi.deactivateEmployee(target.id)
            } else {
                await employeeApi.reactivateEmployee(target.id)
            }

            await loadEmployees()
        } catch (err) {
            setError(
                getErrorMessage(err, t('employees.errors.statusChange')),
            )
        } finally {
            setActionEmployeeId(null)
        }
    }

    const openResetModal = (target: EmployeeDto) => {
        setResetTarget(target)
        setNewPassword('')
        setResetError('')
    }

    const closeResetModal = () => {
        if (resetting) return

        setResetTarget(null)
        setNewPassword('')
        setResetError('')
    }

    const handleResetPassword = async (
        event: FormEvent<HTMLFormElement>,
    ) => {
        event.preventDefault()
        setResetError('')

        if (newPassword.length < 8) {
            setResetError(t('employees.errors.passwordLength'))
            return
        }

        if (!resetTarget) return

        setResetting(true)

        try {
            await employeeApi.resetEmployeePassword(
                resetTarget.id,
                { newPassword },
            )

            closeResetModal()
        } catch (err) {
            setResetError(
                getErrorMessage(err, t('employees.errors.resetPassword')),
            )
        } finally {
            setResetting(false)
        }
    }

    const getRoleLabel = (role: EmployeeRoleName) => {
        return t(`employees.roles.${role}`)
    }

    const roleOptions: EmployeeRoleName[] = isSystemAdmin
        ? ['SystemAdmin', 'Admin', 'Cashier', 'Cook']
        : ['Cashier', 'Cook']

    return (
        <div className="min-h-screen bg-background p-4 md:p-6 lg:p-8">
            <div className="mx-auto max-w-[1800px] space-y-6">
                {/* Header */}
                <div className="flex flex-col justify-between gap-4 sm:flex-row sm:items-center">
                    <div>
                        <h1 className="text-2xl font-bold text-foreground">
                            {t('employees.title')}
                        </h1>
                        <p className="mt-1 text-sm text-muted-foreground">
                            {t('employees.description')}
                        </p>
                    </div>

                    <div className="flex flex-wrap gap-2">
                        <button
                            type="button"
                            onClick={() => void loadEmployees()}
                            disabled={loading}
                            className="inline-flex items-center gap-2 rounded-lg border border-border px-4 py-2.5 text-sm font-medium text-foreground transition hover:bg-muted disabled:opacity-50"
                        >
                            <RefreshCw
                                size={16}
                                className={loading ? 'animate-spin' : ''}
                            />
                            {t('common.refresh')}
                        </button>

                        <button
                            type="button"
                            onClick={openCreateModal}
                            className="inline-flex items-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground transition hover:opacity-90"
                        >
                            <Plus size={17} />
                            {t('employees.addEmployee')}
                        </button>
                    </div>
                </div>

                {/* Summary */}
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <div className="rounded-xl border border-border bg-card p-5">
                        <div className="flex items-center justify-between">
                            <div>
                                <p className="text-sm text-muted-foreground">
                                    {t('employees.totalEmployees')}
                                </p>
                                <p className="mt-2 text-2xl font-bold text-foreground">
                                    {totalCount}
                                </p>
                            </div>
                            <div className="rounded-lg bg-primary/10 p-3 text-primary">
                                <Users size={22} />
                            </div>
                        </div>
                    </div>

                    <div className="rounded-xl border border-border bg-card p-5">
                        <div className="flex items-center justify-between">
                            <div>
                                <p className="text-sm text-muted-foreground">
                                    {t('employees.currentPage')}
                                </p>
                                <p className="mt-2 text-2xl font-bold text-foreground">
                                    {page} / {Math.max(totalPages, 1)}
                                </p>
                            </div>
                            <div className="rounded-lg bg-primary/10 p-3 text-primary">
                                <ShieldCheck size={22} />
                            </div>
                        </div>
                    </div>
                </div>

                {/* Filters */}
                <div className="rounded-xl border border-border bg-card p-4">
                    <div className="grid grid-cols-1 gap-3 md:grid-cols-3">
                        <div className="relative">
                            <Search
                                size={17}
                                className="absolute left-3 top-1/2 -translate-y-1/2 text-muted-foreground"
                            />
                            <input
                                type="text"
                                value={search}
                                onChange={(event) => {
                                    setSearch(event.target.value)
                                    setPage(1)
                                }}
                                placeholder={t('employees.searchPlaceholder')}
                                className="w-full rounded-lg border border-border bg-background py-2.5 pl-10 pr-3 text-sm text-foreground outline-none transition focus:border-primary"
                            />
                        </div>

                        <select
                            value={roleFilter}
                            onChange={(event) => {
                                setRoleFilter(event.target.value)
                                setPage(1)
                            }}
                            className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                        >
                            <option value="">
                                {t('employees.filters.allRoles')}
                            </option>
                            {roleOptions.map((role) => (
                                <option key={role} value={role}>
                                    {getRoleLabel(role)}
                                </option>
                            ))}
                        </select>

                        <select
                            value={statusFilter}
                            onChange={(event) => {
                                setStatusFilter(event.target.value as StatusFilter)
                                setPage(1)
                            }}
                            className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                        >
                            <option value="active">
                                {t('employees.filters.active')}
                            </option>
                            <option value="inactive">
                                {t('employees.filters.inactive')}
                            </option>
                            <option value="all">
                                {t('employees.filters.allStatuses')}
                            </option>
                        </select>
                    </div>
                </div>

                {/* Error */}
                {error && (
                    <div className="flex items-center justify-between gap-3 rounded-lg border border-red-500/30 bg-red-500/10 px-4 py-3 text-sm text-red-500">
                        <span>{error}</span>
                        <button
                            type="button"
                            onClick={() => setError('')}
                            className="shrink-0"
                        >
                            <X size={17} />
                        </button>
                    </div>
                )}

                {/* Table */}
                <div className="overflow-hidden rounded-xl border border-border bg-card">
                    <div className="overflow-x-auto">
                        <table className="w-full min-w-[850px] text-left text-sm">
                            <thead className="bg-muted/50 text-muted-foreground">
                            <tr>
                                <th className="px-5 py-4 font-semibold">
                                    {t('employees.table.employee')}
                                </th>
                                <th className="px-5 py-4 font-semibold">
                                    {t('employees.table.username')}
                                </th>
                                <th className="px-5 py-4 font-semibold">
                                    {t('employees.table.role')}
                                </th>
                                <th className="px-5 py-4 font-semibold">
                                    {t('employees.table.status')}
                                </th>
                                <th className="px-5 py-4 text-right font-semibold">
                                    {t('employees.table.actions')}
                                </th>
                            </tr>
                            </thead>

                            <tbody className="divide-y divide-border">
                            {loading ? (
                                <tr>
                                    <td
                                        colSpan={5}
                                        className="px-5 py-12 text-center text-muted-foreground"
                                    >
                                        <Loader2
                                            size={22}
                                            className="mx-auto mb-2 animate-spin"
                                        />
                                        {t('common.loading')}
                                    </td>
                                </tr>
                            ) : employees.length === 0 ? (
                                <tr>
                                    <td
                                        colSpan={5}
                                        className="px-5 py-12 text-center text-muted-foreground"
                                    >
                                        <Users
                                            size={28}
                                            className="mx-auto mb-2 opacity-50"
                                        />
                                        {t('employees.empty')}
                                    </td>
                                </tr>
                            ) : (
                                employees.map((item) => (
                                    <tr
                                        key={item.id}
                                        className="transition hover:bg-muted/30"
                                    >
                                        <td className="px-5 py-4">
                                            <div className="flex items-center gap-3">
                                                <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full bg-primary/10 font-semibold text-primary">
                                                    {item.fullName
                                                        .charAt(0)
                                                        .toUpperCase()}
                                                </div>
                                                <div>
                                                    <p className="font-semibold text-foreground">
                                                        {item.fullName}
                                                    </p>
                                                    <p className="text-xs text-muted-foreground">
                                                        {item.id}
                                                    </p>
                                                </div>
                                            </div>
                                        </td>

                                        <td className="px-5 py-4 text-foreground">
                                            {item.username}
                                        </td>

                                        <td className="px-5 py-4">
                                                <span className="inline-flex rounded-full bg-primary/10 px-3 py-1 text-xs font-semibold text-primary">
                                                    {getRoleLabel(item.role)}
                                                </span>
                                        </td>

                                        <td className="px-5 py-4">
                                            {item.isActive ? (
                                                <span className="inline-flex items-center gap-1.5 rounded-full bg-green-500/10 px-3 py-1 text-xs font-medium text-green-600">
                                                        <UserCheck size={14} />
                                                    {t('employees.status.active')}
                                                    </span>
                                            ) : (
                                                <span className="inline-flex items-center gap-1.5 rounded-full bg-red-500/10 px-3 py-1 text-xs font-medium text-red-500">
                                                        <UserX size={14} />
                                                    {t('employees.status.inactive')}
                                                    </span>
                                            )}
                                        </td>

                                        <td className="px-5 py-4">
                                            <div className="flex items-center justify-end gap-1">
                                                <button
                                                    type="button"
                                                    title={t('common.edit')}
                                                    onClick={() => openEditModal(item)}
                                                    className="rounded-lg p-2 text-muted-foreground transition hover:bg-muted hover:text-foreground"
                                                >
                                                    <Pencil size={16} />
                                                </button>

                                                <button
                                                    type="button"
                                                    title={t('employees.actions.resetPassword')}
                                                    onClick={() => openResetModal(item)}
                                                    className="rounded-lg p-2 text-muted-foreground transition hover:bg-muted hover:text-foreground"
                                                >
                                                    <KeyRound size={16} />
                                                </button>

                                                <button
                                                    type="button"
                                                    title={
                                                        item.isActive
                                                            ? t('employees.actions.deactivate')
                                                            : t('employees.actions.reactivate')
                                                    }
                                                    disabled={actionEmployeeId === item.id}
                                                    onClick={() => void handleToggleStatus(item)}
                                                    className={`rounded-lg p-2 transition disabled:opacity-50 ${
                                                        item.isActive
                                                            ? 'text-red-500 hover:bg-red-500/10'
                                                            : 'text-green-600 hover:bg-green-500/10'
                                                    }`}
                                                >
                                                    {actionEmployeeId === item.id ? (
                                                        <Loader2 size={16} className="animate-spin" />
                                                    ) : item.isActive ? (
                                                        <UserX size={16} />
                                                    ) : (
                                                        <UserCheck size={16} />
                                                    )}
                                                </button>
                                            </div>
                                        </td>
                                    </tr>
                                ))
                            )}
                            </tbody>
                        </table>
                    </div>

                    {/* Pagination */}
                    <div className="flex flex-col items-center justify-between gap-3 border-t border-border px-5 py-4 sm:flex-row">
                        <p className="text-sm text-muted-foreground">
                            {t('employees.pagination.showing', {
                                count: employees.length,
                                total: totalCount,
                            })}
                        </p>

                        <div className="flex items-center gap-2">
                            <button
                                type="button"
                                disabled={page <= 1 || loading}
                                onClick={() => setPage((current) => current - 1)}
                                className="rounded-lg border border-border p-2 text-foreground transition hover:bg-muted disabled:cursor-not-allowed disabled:opacity-40"
                            >
                                <ChevronLeft size={17} />
                            </button>

                            <span className="min-w-20 text-center text-sm text-foreground">
                                {t('employees.pagination.page', {
                                    page,
                                    totalPages: Math.max(totalPages, 1),
                                })}
                            </span>

                            <button
                                type="button"
                                disabled={
                                    page >= totalPages ||
                                    loading ||
                                    totalPages === 0
                                }
                                onClick={() => setPage((current) => current + 1)}
                                className="rounded-lg border border-border p-2 text-foreground transition hover:bg-muted disabled:cursor-not-allowed disabled:opacity-40"
                            >
                                <ChevronRight size={17} />
                            </button>
                        </div>
                    </div>
                </div>
            </div>

            {/* Create / Edit Modal */}
            {isModalOpen && (
                <div
                    className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/75 p-4"
                    onMouseDown={(event) => {
                        if (event.target === event.currentTarget) closeModal()
                    }}
                >
                    <div className="my-auto w-full max-w-lg rounded-xl border border-border bg-surface shadow-2xl">
                        <div className="flex items-center justify-between border-b border-border px-6 py-4">
                            <h2 className="text-lg font-bold text-foreground">
                                {editingEmployee
                                    ? t('employees.editEmployee')
                                    : t('employees.createEmployee')}
                            </h2>
                            <button
                                type="button"
                                onClick={closeModal}
                                className="rounded-lg p-2 text-muted-foreground hover:bg-muted hover:text-foreground"
                            >
                                <X size={19} />
                            </button>
                        </div>

                        <form onSubmit={handleSave} className="space-y-4 p-6">
                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('employees.fields.fullName')}
                                </label>
                                <input
                                    type="text"
                                    value={form.fullName}
                                    onChange={(event) =>
                                        setForm((current) => ({
                                            ...current,
                                            fullName: event.target.value,
                                        }))
                                    }
                                    className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                                    required
                                />
                            </div>

                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('employees.fields.username')}
                                </label>
                                <input
                                    type="text"
                                    value={form.username}
                                    onChange={(event) =>
                                        setForm((current) => ({
                                            ...current,
                                            username: event.target.value,
                                        }))
                                    }
                                    className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                                    required
                                />
                            </div>

                            {!editingEmployee && (
                                <div>
                                    <label className="mb-1.5 block text-sm font-medium text-foreground">
                                        {t('employees.fields.password')}
                                    </label>
                                    <input
                                        type="password"
                                        value={form.password}
                                        onChange={(event) =>
                                            setForm((current) => ({
                                                ...current,
                                                password: event.target.value,
                                            }))
                                        }
                                        minLength={8}
                                        autoComplete="new-password"
                                        className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                                        required
                                    />
                                </div>
                            )}

                            {(!editingEmployee || isSystemAdmin) && (
                                <div>
                                    <label className="mb-1.5 block text-sm font-medium text-foreground">
                                        {t('employees.fields.role')}
                                    </label>
                                    <select
                                        value={form.role}
                                        onChange={(event) =>
                                            setForm((current) => ({
                                                ...current,
                                                role: event.target.value as EmployeeRoleName,
                                            }))
                                        }
                                        className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                                    >
                                        {roleOptions.map((role) => (
                                            <option key={role} value={role}>
                                                {getRoleLabel(role)}
                                            </option>
                                        ))}
                                    </select>
                                </div>
                            )}

                            {formError && (
                                <div className="rounded-lg border border-red-500/30 bg-red-500/10 px-3 py-2.5 text-sm text-red-500">
                                    {formError}
                                </div>
                            )}

                            <div className="flex justify-end gap-3 border-t border-border pt-4">
                                <button
                                    type="button"
                                    onClick={closeModal}
                                    disabled={saving}
                                    className="rounded-lg border border-border px-4 py-2.5 text-sm font-medium text-foreground transition hover:bg-muted disabled:opacity-50"
                                >
                                    {t('common.cancel')}
                                </button>

                                <button
                                    type="submit"
                                    disabled={saving}
                                    className="inline-flex items-center gap-2 rounded-lg bg-primary px-5 py-2.5 text-sm font-semibold text-primary-foreground transition hover:opacity-90 disabled:opacity-50"
                                >
                                    {saving && (
                                        <Loader2 size={16} className="animate-spin" />
                                    )}
                                    {saving
                                        ? t('common.saving')
                                        : t('common.save')}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}

            {/* Reset Password Modal */}
            {resetTarget && (
                <div
                    className="fixed inset-0 z-50 flex items-center justify-center overflow-y-auto bg-black/75 p-4"
                    onMouseDown={(event) => {
                        if (event.target === event.currentTarget) closeResetModal()
                    }}
                >
                    <div className="my-auto w-full max-w-md rounded-xl border border-border bg-surface shadow-2xl">
                        <div className="flex items-center justify-between border-b border-border px-6 py-4">
                            <div>
                                <h2 className="text-lg font-bold text-foreground">
                                    {t('employees.resetPassword.title')}
                                </h2>
                                <p className="mt-1 text-sm text-muted-foreground">
                                    {resetTarget.fullName}
                                </p>
                            </div>
                            <button
                                type="button"
                                onClick={closeResetModal}
                                className="rounded-lg p-2 text-muted-foreground hover:bg-muted hover:text-foreground"
                            >
                                <X size={19} />
                            </button>
                        </div>

                        <form
                            onSubmit={handleResetPassword}
                            className="space-y-4 p-6"
                        >
                            <div>
                                <label className="mb-1.5 block text-sm font-medium text-foreground">
                                    {t('employees.resetPassword.newPassword')}
                                </label>
                                <input
                                    type="password"
                                    value={newPassword}
                                    onChange={(event) =>
                                        setNewPassword(event.target.value)
                                    }
                                    minLength={8}
                                    autoComplete="new-password"
                                    className="w-full rounded-lg border border-border bg-background px-3 py-2.5 text-sm text-foreground outline-none focus:border-primary"
                                    required
                                />
                            </div>

                            {resetError && (
                                <div className="rounded-lg border border-red-500/30 bg-red-500/10 px-3 py-2.5 text-sm text-red-500">
                                    {resetError}
                                </div>
                            )}

                            <div className="flex justify-end gap-3 border-t border-border pt-4">
                                <button
                                    type="button"
                                    onClick={closeResetModal}
                                    disabled={resetting}
                                    className="rounded-lg border border-border px-4 py-2.5 text-sm font-medium text-foreground transition hover:bg-muted disabled:opacity-50"
                                >
                                    {t('common.cancel')}
                                </button>

                                <button
                                    type="submit"
                                    disabled={resetting}
                                    className="inline-flex items-center gap-2 rounded-lg bg-primary px-5 py-2.5 text-sm font-semibold text-primary-foreground transition hover:opacity-90 disabled:opacity-50"
                                >
                                    {resetting && (
                                        <Loader2 size={16} className="animate-spin" />
                                    )}
                                    {resetting
                                        ? t('common.saving')
                                        : t('employees.resetPassword.submit')}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}
        </div>
    )
}
