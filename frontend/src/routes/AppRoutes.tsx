// src/routes/AppRoutes.tsx
import { Routes, Route, Navigate } from 'react-router-dom';
import { HomePage } from '../pages/HomePage';
import { LoginPage } from '@/pages/Auth/LoginPage';
import { RegisterPage } from '../pages/Auth/RegisterPage';
import { ProtectedRoute } from './ProtectedRoute';
import { AccountPage } from '../pages/AccountPage';
import { SendOtpPage } from '@/pages/Auth/SendOtpPage';
import { ResetPasswordPage } from '@/pages/Auth/ResetPasswordPage';
import { ListCategoryPage } from '@/pages/ListCategoryPage';
import ProductDetailPage from '@/pages/ProductDetailPage';
import { ProductListPage } from '@/pages/ProductListPage';
import { CartPage } from '@/pages/CartPage';
import { CheckoutPage } from '@/pages/CheckoutPage';
import { PublicRestaurantPage } from '@/pages/PublicRestaurantPage';
import { PromotionsPage } from '@/pages/PromotionsPage';

import AdminUsersPage from '@/pages/Admin/AdminUsersPage';
import AdminOrdersPage from '@/pages/Admin/AdminOrdersPage';
import AdminReviewsPage from '@/pages/Admin/AdminReviewsPage';
import AdminShippersPage from '@/pages/Admin/AdminShippersPage';
import AdminCategoriesPage from '@/pages/Admin/AdminCategoriesPage';
import AdminDashboardPage from '@/pages/Admin/AdminDashboardPage';
import AdminFinancePage from '@/pages/Admin/AdminFinancePage';
import AdminAiAnalyticsPage from '@/pages/Admin/AdminAiAnalyticsPage';
import AdminProductsPage from '@/pages/Admin/AdminProductsPage';
import VoucherManagementPage from '@/pages/Admin/VoucherManagementPage';
import RestaurantDashboardPage from '@/pages/Restaurant/RestaurantDashboardPage';
import RestaurantManagementPage from '@/pages/Restaurant/RestaurantManagementPage';
import RestaurantOrdersPage from '@/pages/Restaurant/RestaurantOrdersPage';
import RestaurantModifiersPage from '@/pages/Restaurant/RestaurantModifiersPage';
import RestaurantApplyPage from '@/pages/Restaurant/RestaurantApplyPage';
import AdminRestaurantsPage from '@/pages/Admin/AdminRestaurantsPage';
import AdminRoleAppealsPage from '@/pages/Admin/AdminRoleAppealsPage';
import ShipperHomePage from '@/pages/Shipper/ShipperHomePage';
import ShipperOrdersPage from '@/pages/Shipper/ShipperOrdersPage';
import ShipperAssignedPage from '@/pages/Shipper/ShipperAssignedPage';
import ShipperProfilePage from '@/pages/Shipper/ShipperProfilePage';
import ShipperApplyPage from '@/pages/Shipper/ShipperApplyPage';
import { RestaurantApprovalRoute } from '@/routes/RestaurantApprovalRoute';
import { PaymentCallbackPage } from '@/pages/PaymentCallbackPage';



export function AppRoutes() {
  return (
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
  );
}