export const formatMoney = (amount: number) =>
    new Intl.NumberFormat('tg-TJ', { style: 'currency', currency: 'TJS' }).format(amount)

/** Parses "12,5" or "12.5"; NaN when empty or not a number. */
export const parseAmount = (value: string) =>
    value.trim() === '' ? Number.NaN : Number(value.replace(',', '.'))

export const inputClass =
    'w-full rounded-xl border border-white/10 bg-background px-3 py-2.5 text-sm text-text-primary outline-none transition placeholder:text-text-secondary focus:border-brand-yellow disabled:opacity-60'

export const primaryButton =
    'inline-flex items-center justify-center gap-2 rounded-xl bg-brand-yellow px-4 py-2.5 text-sm font-semibold text-black transition hover:brightness-95 disabled:cursor-not-allowed disabled:opacity-50'

export const secondaryButton =
    'inline-flex items-center justify-center gap-2 rounded-xl border border-white/10 bg-surface px-4 py-2.5 text-sm font-medium text-text-primary transition hover:bg-white/5 disabled:cursor-not-allowed disabled:opacity-50'
