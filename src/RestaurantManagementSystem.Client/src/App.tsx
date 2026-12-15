
import { RouterProvider } from 'react-router-dom'

import { router } from './app/router/AppRouter'
import { AuthProvider } from './app/providers/AuthProvider'
import { ThemeProvider } from './app/providers/ThemeProvider'
import { RestaurantSettingsProvider } from './app/providers/RestaurantSettingsProvider'

function App() {
    return (
        <ThemeProvider>
            <AuthProvider>
                <RestaurantSettingsProvider>
                    <RouterProvider router={router} />
                </RestaurantSettingsProvider>
            </AuthProvider>
        </ThemeProvider>
    )
}

export default App
