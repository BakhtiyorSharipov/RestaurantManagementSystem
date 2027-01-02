import i18n from '../i18n'

/** How a product is sold; numbers match the API. Piece, Portion and Box are whole numbers. */
export const SalesUnit = {
    Piece: 0,
    Kilogram: 1,
    Gram: 2,
    Litre: 3,
    Portion: 4,
    Box: 5,
} as const

export type SalesUnit = (typeof SalesUnit)[keyof typeof SalesUnit]

export const SALES_UNITS: SalesUnit[] = [0, 1, 2, 3, 4, 5]

const UNIT_KEYS: Record<number, string> = {
    0: 'piece',
    1: 'kilogram',
    2: 'gram',
    3: 'litre',
    4: 'portion',
    5: 'box',
}

export function isWholeUnit(unit: number | undefined | null): boolean {
    return unit === undefined || unit === null || unit === 0 || unit === 4 || unit === 5
}

/** Short unit label, e.g. "kg", "L", "pcs". */
export function unitLabel(unit: number | undefined | null): string {
    return i18n.t(`units.${UNIT_KEYS[unit ?? 0] ?? 'piece'}`)
}

/** "5.5 kg", "250 g", "2 pcs". Up to 3 decimals, without trailing zeros. */
export function formatQuantity(quantity: number, unit: number | undefined | null): string {
    const value = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 3 }).format(quantity)
    return `${value} ${unitLabel(unit)}`
}

/** Same rule as the server: whole numbers for counted units, up to 3 decimals otherwise. */
export function isValidQuantity(quantity: number, unit: number | undefined | null): boolean {
    if (!Number.isFinite(quantity) || quantity <= 0 || quantity > 10000) return false
    return isWholeUnit(unit)
        ? Number.isInteger(quantity)
        : Math.round(quantity * 1000) === quantity * 1000
}

/** A product inside a combo: "Burger", or "0.2 kg Salad" when it is not one piece. */
export function formatComboPart(name: string, quantity: number, unit: number | undefined | null): string {
    return quantity === 1 && (unit ?? 0) === 0 ? name : `${formatQuantity(quantity, unit)} ${name}`
}
