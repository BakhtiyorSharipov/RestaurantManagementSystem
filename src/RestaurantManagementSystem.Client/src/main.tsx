import { AppBoundary } from './AppBoundary'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import './i18n'
import App from './App.tsx'


createRoot(document.getElementById('root')!).render(
    <StrictMode>
        <AppBoundary><App /></AppBoundary>
    </StrictMode>,
)
