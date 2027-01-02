// src/routes/AppRoutes.tsx
import { lazy, Suspense, type ComponentType } from 'react';
import { Routes, Route, Navigate } from 'react-router-dom';
import Spinner from '@/components/ui/Spinner';
import { ProtectedRoute } from './ProtectedRoute';
import { RestaurantApprovalRoute } from '@/routes/RestaurantApprovalRoute';

function lazyNamed<TModule, TKey extends keyof TModule>(
  factory: () => Promise<TModule>,
  exportName: TKey,
) {
  return lazy(async () => {
    const mod = await factory();
    return { default: mod[exportName] as ComponentType<any> };
  });
}

// Public & Customer pages
const HomePage = lazyNamed(() => import('../pages/HomePage'), 'HomePage');
const LoginPage = lazyNamed(() => import('@/pages/Auth/LoginPage'), 'LoginPage');
const RegisterPage = lazyNamed(() => import('../pages/Auth/RegisterPage'), 'RegisterPage');
const SendOtpPage = lazyNamed(() => import('@/pages/Auth/SendOtpPage'), 'SendOtpPage');
const ResetPasswordPage = lazyNamed(() => import('@/pages/Auth/ResetPasswordPage'), 'ResetPasswordPage');
const ListCategoryPage = lazyNamed(() => import('@/pages/ListCategoryPage'), 'ListCategoryPage');
const ProductDetailPage = lazy(() => import('@/pages/ProductDetailPage'));
const ProductListPage = lazyNamed(() => import('@/pages/ProductListPage'), 'ProductListPage');
const PublicRestaurantPage = lazyNamed(() => import('@/pages/PublicRestaurantPage'), 'PublicRestaurantPage');
const PromotionsPage = lazyNamed(() => import('@/pages/PromotionsPage'), 'PromotionsPage');
const CartPage = lazyNamed(() => import('@/pages/CartPage'), 'CartPage');
const CheckoutPage = lazyNamed(() => import('@/pages/CheckoutPage'), 'CheckoutPage');
const PaymentCallbackPage = lazyNamed(() => import('@/pages/PaymentCallbackPage'), 'PaymentCallbackPage');
const AccountPage = lazyNamed(() => import('../pages/AccountPage'), 'AccountPage');

// Admin pages
const AdminDashboardPage = lazy(() => import('@/pages/Admin/AdminDashboardPage'));
const AdminFinancePage = lazy(() => import('@/pages/Admin/AdminFinancePage'));
const AdminAiAnalyticsPage = lazy(() => import('@/pages/Admin/AdminAiAnalyticsPage'));
const AdminUsersPage = lazy(() => import('@/pages/Admin/AdminUsersPage'));
const AdminRoleAppealsPage = lazy(() => import('@/pages/Admin/AdminRoleAppealsPage'));
const AdminOrdersPage = lazy(() => import('@/pages/Admin/AdminOrdersPage'));
const AdminShippersPage = lazy(() => import('@/pages/Admin/AdminShippersPage'));
const AdminRestaurantsPage = lazy(() => import('@/pages/Admin/AdminRestaurantsPage'));
const AdminReviewsPage = lazy(() => import('@/pages/Admin/AdminReviewsPage'));
const AdminCategoriesPage = lazy(() => import('@/pages/Admin/AdminCategoriesPage'));
const AdminProductsPage = lazy(() => import('@/pages/Admin/AdminProductsPage'));
const VoucherManagementPage = lazy(() => import('@/pages/Admin/VoucherManagementPage'));

// Restaurant pages
const RestaurantDashboardPage = lazy(() => import('@/pages/Restaurant/RestaurantDashboardPage'));
const RestaurantManagementPage = lazy(() => import('@/pages/Restaurant/RestaurantManagementPage'));
const RestaurantOrdersPage = lazy(() => import('@/pages/Restaurant/RestaurantOrdersPage'));
const RestaurantModifiersPage = lazy(() => import('@/pages/Restaurant/RestaurantModifiersPage'));
const RestaurantApplyPage = lazy(() => import('@/pages/Restaurant/RestaurantApplyPage'));

// Shipper pages
const ShipperHomePage = lazy(() => import('@/pages/Shipper/ShipperHomePage'));
const ShipperApplyPage = lazy(() => import('@/pages/Shipper/ShipperApplyPage'));
const ShipperOrdersPage = lazy(() => import('@/pages/Shipper/ShipperOrdersPage'));
const ShipperAssignedPage = lazy(() => import('@/pages/Shipper/ShipperAssignedPage'));
const ShipperProfilePage = lazy(() => import('@/pages/Shipper/ShipperProfilePage'));

function RouteLoadingFallback() {
  return (
    <div className="flex min-h-[55vh] flex-col items-center justify-center gap-3 text-sm text-slate-500">
      <Spinner size="lg" />
      <span>Đang tải trang...</span>
    </div>
  );
}

export function AppRoutes() {
  return (
    <Suspense fallback={<RouteLoadingFallback />}>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/send-otp" element={<SendOtpPage />} />
        <Route path="/reset-password" element={<ResetPasswordPage />} />
        <Route path="/list-category" element={<ListCategoryPage />} />
        <Route path="/product/:productId" element={<ProductDetailPage />} />
        <Route path="/restaurants/:restaurantId" element={<PublicRestaurantPage />} />
        <Route path="/promotions" element={<PromotionsPage />} />
        <Route path="/products" element={<ProductListPage />} />
        <Route path="/cart" element={<ProtectedRoute><CartPage /></ProtectedRoute>} />
        <Route path="/checkout" element={<ProtectedRoute><CheckoutPage /></ProtectedRoute>} />
        <Route path="/payment/callback" element={<PaymentCallbackPage />} />
        {/* Route cần đăng nhập mới vào được */}
        <Route
          path="/account"
          element={
            <ProtectedRoute>
              <AccountPage />
            </ProtectedRoute>
          }
        />
        {/* Admin */}
        <Route
          path="/admin"
          element={
            <ProtectedRoute requiredRoles={['Admin']}>
              <AdminDashboardPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/admin/finance"
          element={
            <ProtectedRoute requiredRoles={['Admin']}>
              <AdminFinancePage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/admin/ai-analytics"
          element={
            <ProtectedRoute requiredRoles={['Admin']}>
              <AdminAiAnalyticsPage />
            </ProtectedRoute>
          }
        />
        <Route path="/admin/users" element={<ProtectedRoute requiredRoles={['Admin']}><AdminUsersPage /></ProtectedRoute>} />
        <Route path="/admin/role-appeals" element={<ProtectedRoute requiredRoles={['Admin']}><AdminRoleAppealsPage /></ProtectedRoute>} />
        <Route path="/admin/orders" element={<ProtectedRoute requiredRoles={['Admin']}><AdminOrdersPage /></ProtectedRoute>} />
        <Route path="/admin/shippers" element={<ProtectedRoute requiredRoles={['Admin']}><AdminShippersPage /></ProtectedRoute>} />
        <Route path="/admin/restaurants" element={<ProtectedRoute requiredRoles={['Admin']}><AdminRestaurantsPage /></ProtectedRoute>} />
        <Route path="/admin/reviews" element={<ProtectedRoute requiredRoles={['Admin']}><AdminReviewsPage /></ProtectedRoute>} />
        <Route path="/admin/categories" element={<ProtectedRoute requiredRoles={['Admin']}><AdminCategoriesPage /></ProtectedRoute>} />
        <Route path="/admin/products" element={<ProtectedRoute requiredRoles={['Admin']}><AdminProductsPage /></ProtectedRoute>} />
        <Route path="/admin/vouchers" element={<ProtectedRoute requiredRoles={['Admin']}><VoucherManagementPage workspace="admin" /></ProtectedRoute>} />
        <Route path="/restaurant" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><RestaurantDashboardPage /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/restaurant/settings" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><RestaurantManagementPage /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/restaurant/apply" element={<ProtectedRoute><RestaurantApplyPage /></ProtectedRoute>} />
        <Route path="/restaurant/orders" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><RestaurantOrdersPage /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/restaurant/profile" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><RestaurantManagementPage /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/restaurant/menu" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><AdminProductsPage workspace="restaurant" /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/restaurant/modifiers" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><RestaurantModifiersPage /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/restaurant/vouchers" element={<ProtectedRoute requiredRoles={['RestaurantOwner', 'RestaurantStaff']}><RestaurantApprovalRoute><VoucherManagementPage workspace="restaurant" /></RestaurantApprovalRoute></ProtectedRoute>} />
        <Route path="/shipper" element={<ProtectedRoute requiredRoles={['Shipper']}><ShipperHomePage /></ProtectedRoute>} />
        <Route path="/shipper/apply" element={<ProtectedRoute><ShipperApplyPage /></ProtectedRoute>} />
        <Route path="/shipper/orders" element={<ProtectedRoute requiredRoles={['Shipper']}><ShipperOrdersPage /></ProtectedRoute>} />
        <Route path="/shipper/assigned" element={<ProtectedRoute requiredRoles={['Shipper']}><ShipperAssignedPage /></ProtectedRoute>} />
        <Route path="/shipper/profile" element={<ProtectedRoute requiredRoles={['Shipper']}><ShipperProfilePage /></ProtectedRoute>} />
        {/* 404 — không khớp route nào thì quay về Home */}
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </Suspense>
  );
}
