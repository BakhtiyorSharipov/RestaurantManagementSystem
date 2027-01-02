import type { ReactNode } from 'react'
import { X } from 'lucide-react'

interface ModalProps {
    title: string
    onClose: () => void
    children: ReactNode
    wide?: boolean
}

/** A dialog over the page; closes on the backdrop or the X. */
export default function Modal({ title, onClose, children, wide = false }: ModalProps) {
    return (
        <div
            className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/75 p-4 sm:items-center"
            onMouseDown={(event) => {
                if (event.target === event.currentTarget) onClose()
            }}
        >
            <div
                role="dialog"
                aria-label={title}
                className={`w-full ${wide ? 'max-w-4xl' : 'max-w-lg'} rounded-2xl border border-white/10 bg-surface p-5 text-text-primary shadow-2xl`}
            >
                <div className="mb-4 flex items-center justify-between gap-4">
                    <h2 className="text-lg font-semibold">{title}</h2>
                    <button
                        type="button"
                        onClick={onClose}
                        aria-label="Close"
                        className="rounded-lg p-1.5 text-text-secondary transition hover:bg-white/5"
                    >
                        <X size={18} />
                    </button>
                </div>
                {children}
            </div>
        </div>
    )
}
