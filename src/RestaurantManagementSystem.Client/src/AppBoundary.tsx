import { Component, useEffect, type ReactNode } from 'react'

// Never log the exception payload, URL, form data or component stack.
export function RecoveryPage() {
    useEffect(() => {
        const event = { at: new Date().toISOString(), code: 'UI_RENDER_FAILURE' }
        console.error('[RMS]', event)
        try { sessionStorage.setItem('rms:last-ui-error', JSON.stringify(event)) } catch { /* private browsing */ }
    }, [])
    return (
        <main role="alert" translate="no" className="min-h-screen bg-slate-100 grid place-items-center p-6 text-slate-900">
            <section className="max-w-md rounded-2xl bg-white p-8 shadow">
                <p className="text-sm font-semibold text-teal-700">Restaurant Management System</p>
                <h1 className="my-4 text-2xl font-bold">This screen couldn’t be displayed</h1>
                <p>Turn off browser translation and reload. Check whether your last change was saved before repeating an order or payment.</p>
                <button type="button" onClick={() => window.location.reload()}
                    className="mt-6 rounded-lg bg-teal-700 px-5 py-3 font-semibold text-white">Reload application</button>
            </section>
        </main>
    )
}

export class AppBoundary extends Component<{children: ReactNode}> {
    state = { failed: false }
    static getDerivedStateFromError() { return { failed: true } }
    render() { return this.state.failed ? <RecoveryPage /> : this.props.children }
}
