import React from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import { AdminLayout } from './AdminLayout';
import { ClientLayout } from './ClientLayout';
import { AuthProvider, getPrincipalDestination, useAuth } from '../shared/auth/AuthContext';
import { AdminAuthPage } from '../admin/auth/AdminAuthPage';
import { AuthPage as ClientAuthPage } from '../client/auth/AuthPage';
import HomePage from '../client/home/HomePage';
import { OrderingPage } from '../client/ordering/OrderingPage';
import { TournamentsPage } from '../client/tournaments/TournamentsPage';
import { WalletPage } from '../client/wallet/WalletPage';
import { InvoicesPage } from '../client/invoices/InvoicesPage';
import { AccountPage } from '../client/account/AccountPage';
import { DashboardPage } from '../admin/dashboard/DashboardPage';
import { ComputersPage } from '../admin/computers/ComputersPage';
import { CustomersPage } from '../admin/customers/CustomersPage';
import { OrdersPage } from '../admin/orders/OrdersPage';
import { ProductsPage } from '../admin/products/ProductsPage';
import { InventoryPage } from '../admin/inventory/InventoryPage';
import { InvoicesPage as AdminInvoicesPage } from '../admin/invoices/InvoicesPage';
import { TournamentsPage as AdminTournamentsPage } from '../admin/tournaments/TournamentsPage';
import { StaffPage } from '../admin/staff/StaffPage';
import { ReportsPage } from '../admin/reports/ReportsPage';
import { TopUpsPage } from '../admin/topups/TopUpsPage';
import { PromotionsPage } from '../admin/promotions/PromotionsPage';
import { RolesPage } from '../admin/roles/RolesPage';

const admin={
  dashboard:['Tổng quan','C'],computers:['Máy','C'],customers:['Khách hàng','B'],topups:['Nạp tại quầy','M'],orders:['Order','D'],products:['Sản phẩm','D'],inventory:['Kho','E'],invoices:['Hóa đơn & thanh toán','E'],tournaments:['Giải đấu','B'],staff:['Nhân viên','A'],reports:['Báo cáo','E']
};

const clientPages={
  tournaments:['Giải đấu','Danh sách giải, đăng ký và team của tôi.'],
  wallet:['Ví','Nạp tiền và xem lịch sử giao dịch.'],
  ordering:['Gọi món','Menu đồ ăn, giỏ hàng và theo dõi order.'],
  invoices:['Hóa đơn','Hóa đơn và lịch sử chơi.'],
  account:['Tài khoản','Hồ sơ và cài đặt tài khoản.'],
};

const clientComponents = { tournaments: TournamentsPage, ordering: OrderingPage, wallet: WalletPage, invoices: InvoicesPage, account: AccountPage };
const adminComponents = { dashboard: DashboardPage, computers: ComputersPage, customers: CustomersPage, topups: TopUpsPage, orders: OrdersPage, products: ProductsPage, inventory: InventoryPage, invoices: AdminInvoicesPage, tournaments: AdminTournamentsPage, staff: StaffPage, reports: ReportsPage };
const adminPermissions = {
  computers: 'computer.view', customers: 'customer.view', orders: 'order.view', products: 'product.view',
  inventory: 'stockreceipt.view', invoices: 'invoice.view', tournaments: 'tournament.view',
  staff: 'employee.view', reports: 'report.view',
  topups: 'wallet.topup',
};

function AuthArea({ accountType, children }) {
  const { principal, loading } = useAuth();
  if (loading) return <div className="auth-loading" aria-label="Đang kiểm tra phiên"/>;
  if (!principal) return <Navigate to={accountType === 'customer' ? '/client/auth' : '/admin/auth'} replace/>;
  if (principal && principal.type !== accountType) return <Navigate to={getPrincipalDestination(principal)} replace/>;
  return children;
}

function PermissionRoute({ permission, children }) {
  const { principal, loading } = useAuth();
  if (loading) return <div className="auth-loading" aria-label="Đang kiểm tra phiên"/>;
  if (principal?.type === 'employee' && permission) {
    const required = Array.isArray(permission) ? permission : [permission];
    if (permission === 'role.manage' && principal.role !== 'Admin') return <Navigate to={getPrincipalDestination(principal)} replace/>;
    if (!required.some((item) => principal.permissions.includes(item))) return <Navigate to={getPrincipalDestination(principal)} replace/>;
  }
  return children;
}

function RouteTree() {
  return <Routes>
    <Route path="/" element={<Navigate to="/client/home" replace/>}/>
    <Route path="/admin/auth" element={<AdminAuthPage/>}/>
    <Route path="/client/auth" element={<ClientAuthPage/>}/>
    <Route path="/admin" element={<AuthArea accountType="employee"><AdminLayout/></AuthArea>}>
      <Route index element={<Navigate to="dashboard" replace/>}/>
      {Object.keys(admin).map((path) => { const Page = adminComponents[path]; return <Route key={path} path={path} element={<PermissionRoute permission={adminPermissions[path]}><Page/></PermissionRoute>}/>; })}
      <Route path="promotions" element={<PermissionRoute permission="promotion.view"><PromotionsPage/></PermissionRoute>}/>
      <Route path="roles" element={<PermissionRoute permission="role.manage"><RolesPage/></PermissionRoute>}/>
    </Route>
    <Route path="/client" element={<AuthArea accountType="customer"><ClientLayout/></AuthArea>}>
      <Route index element={<Navigate to="home" replace/>}/>
      <Route path="home" element={<HomePage/>}/>
      {Object.keys(clientPages).map((path) => { const Page = clientComponents[path]; return <Route key={path} path={path} element={<Page/>}/>; })}
    </Route>
    <Route path="*" element={<Navigate to="/client/home" replace/>}/>
  </Routes>
}

export function AppRoutes() {
  return <AuthProvider><RouteTree/></AuthProvider>;
}
