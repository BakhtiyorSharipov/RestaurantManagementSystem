namespace RestaurantManagementSystem.API.Controllers;

public static class ApiEndpoints
{
    private const string ApiBase = "api";

    public static class Versions
    {
        public const string V1 = "1.0";
        public const string V2 = "2.0";

        public static class Authentication
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/authentication";
        }
        
        public static class Employees
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/employees";
        }
        
        public static class Categories
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/categories";
        }
        
        public static class Products
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/products";
        }
        
        public static class ExpenseCategories
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/expense-categories";
        }
        
        public static class Expenses
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/expenses";
        }
        
        public static class Dashboard
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/dashboard";
        }
        
        public static class Orders
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/orders";
        }
        
        public static class Reports
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/reports";
        }
        
        public static class Settings
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/settings";
        }

        public static class Customers
        {
            public const string ControllerRoute =
                ApiBase + "/v{version:apiVersion}/customers";
        }
    }
}