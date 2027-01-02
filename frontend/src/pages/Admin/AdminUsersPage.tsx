import { useEffect, useState } from 'react';
import { CalendarDays, Eye, Lock, Mail, Pencil, Phone, RefreshCw, Search, ShieldOff, Trash2, Unlock, Users, X } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { AdminModal } from '@/components/admin/AdminModal';
import { ConfirmationModal } from '@/components/modals/ConfirmationModal';
import { EmptyState, LoadingState, PageHeader, PaginationBar, Panel } from '@/components/admin/AdminUI';
import Input from '@/components/ui/Input';
import Button from '@/components/ui/Button';
import { AdminUser, AdminUserDetail, adminService, PagedResult } from '@/services/admin.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { getImageUrl } from '@/utils/image';
import { appToast, getApiErrorMessage } from '@/utils/toast';

const money = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

export default function AdminUsersPage() {
  const [result, setResult] = useState<PagedResult<AdminUser> | null>(null);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState<'all' | 'active' | 'blocked'>('all');
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(true);
  const [processingId, setProcessingId] = useState<string | null>(null);
  const [confirmingUser, setConfirmingUser] = useState<AdminUser | null>(null);
  const [deletingUser, setDeletingUser] = useState<AdminUser | null>(null);
  const [error, setError] = useState('');
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null);
  const [selectedUser, setSelectedUser] = useState<AdminUserDetail | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState('');
  const [isEditing, setIsEditing] = useState(false);
  const [editFullName, setEditFullName] = useState('');
  const [editPhone, setEditPhone] = useState('');
  const [avatarFile, setAvatarFile] = useState<File | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [restrictingRole, setRestrictingRole] = useState<string | null>(null);
  const [restrictionReason, setRestrictionReason] = useState('');
  const [isRestrictingRole, setIsRestrictingRole] = useState(false);

  // Tải danh sách người dùng
  const loadUsers = async (isMounted = true, silent = false) => {
    if (!silent) setLoading(true);
    if (!silent) setError('');
    try {
      const data = await adminService.getUsers({
        searchQuery: search.trim() || undefined,
        isActive: statusFilter === 'all' ? undefined : statusFilter === 'active',
        page,
        pageSize: 10,
      });
      if (isMounted) {
        setResult(data);
        setError('');
      }
    } catch {
      if (isMounted && !silent) setError('Không thể tải danh sách tài khoản.');
    } finally {
      if (isMounted && !silent) setLoading(false);
    }
  };

  useEffect(() => {
    let isSubscribed = true;
    void loadUsers(isSubscribed, false);
    return () => {
      isSubscribed = false;
    };
  }, [search, statusFilter, page]);

  useRealtimeRefresh(['roles', 'admin'], () => {
    void loadUsers(true, true);
  });

  useEffect(() => {
    if (!selectedUserId) {
      setSelectedUser(null);
      return;
    }
    let isSubscribed = true;
    setDetailLoading(true);
    setDetailError('');
    adminService.getUserDetail(selectedUserId)
      .then((user) => {
        if (!isSubscribed || !user) return;
        setSelectedUser(user);
        setEditFullName(user.fullName);
        setEditPhone(user.phone);
      })
      .catch(() => {
        if (isSubscribed) setDetailError('Không tải được thông tin tài khoản.');
      })
      .finally(() => {
        if (isSubscribed) setDetailLoading(false);
      });
    return () => { isSubscribed = false; };
  }, [selectedUserId]);

  // Xử lý Khóa / Mở khóa tài khoản
  async function handleToggleUser(user: AdminUser) {
    setProcessingId(user.id);
    setError('');

    try {
      if (user.isActive) {
        await adminService.blockUser(user.id);
        appToast.info(`Đã khóa tài khoản ${user.fullName}.`);
      } else {
        await adminService.unblockUser(user.id);
        appToast.success(`Đã mở khóa tài khoản ${user.fullName}.`);
      }
      setConfirmingUser(null);
      invalidateTopics(['roles', 'admin']);
      await loadUsers(true, true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể cập nhật trạng thái tài khoản.');
      setError(message);
      appToast.error(message);
    } finally {
      setProcessingId(null);
    }
  }

  async function handleDeleteUser(user: AdminUser) {
    setProcessingId(user.id);
    setError('');
    try {
      await adminService.deleteUser(user.id);
      setDeletingUser(null);
      if (selectedUserId === user.id) setSelectedUserId(null);
      appToast.success(`Đã xóa tài khoản ${user.fullName}.`);
      invalidateTopics(['roles', 'admin']);
      await loadUsers(true, true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể xóa tài khoản.');
      setError(message);
      appToast.error(message);
    } finally {
      setProcessingId(null);
    }
  }

  async function handleSaveUser(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedUser) return;
    setIsSaving(true);
    setDetailError('');
    const formData = new FormData();
    formData.append('FullName', editFullName.trim());
    formData.append('Phone', editPhone.trim());
    formData.append('Email', selectedUser.email);
    if (avatarFile) formData.append('Avatar', avatarFile);
    try {
      await adminService.updateUser(selectedUser.id, formData);
      const updatedUser = await adminService.getUserDetail(selectedUser.id);
      if (updatedUser) setSelectedUser(updatedUser);
      setAvatarFile(null);
      setIsEditing(false);
      appToast.success('Đã cập nhật thông tin tài khoản.');
      invalidateTopics(['roles', 'admin']);
      await loadUsers(true, true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể cập nhật tài khoản. Hãy kiểm tra email, số điện thoại và ảnh đại diện.');
      setDetailError(message);
      appToast.error(message);
    } finally {
      setIsSaving(false);
    }
  }

  async function handleSuspendRole(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedUser || !restrictingRole) return;
    setIsRestrictingRole(true);
    setDetailError('');
    try {
      await adminService.suspendUserRole(selectedUser.id, restrictingRole, restrictionReason.trim());
      const updatedUser = await adminService.getUserDetail(selectedUser.id);
      if (updatedUser) setSelectedUser(updatedUser);
      setRestrictingRole(null);
      setRestrictionReason('');
      appToast.warning(`Đã thu hồi quyền ${restrictingRole} của ${selectedUser.fullName}.`);
      invalidateTopics(['roles', 'restaurant', 'shipper', 'admin']);
      await loadUsers(true, true);
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể thu hồi quyền. Hãy kiểm tra lý do và thử lại.');
      setDetailError(message);
      appToast.error(message);
    } finally {
      setIsRestrictingRole(false);
    }
  }

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Người dùng & Quyền"
        title="Quản lý Tài khoản"
        description="Tìm kiếm người dùng, theo dõi chi tiêu, khóa/mở khóa tài khoản và quản lý quyền vai trò."
        action={
          <button
            type="button"
            onClick={() => void loadUsers()}
            disabled={loading}
            className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-orange-300 hover:text-orange-700 disabled:opacity-50"
          >
            <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
            Tải lại
          </button>
        }
      />

      {error && (
        <div role="alert" className="mb-4 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </div>
      )}

      <Panel>
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 bg-slate-50/50 p-4">
          <div className="flex flex-wrap items-center gap-3">
            <Input
              value={search}
              onChange={(event) => {
                setSearch(event.target.value);
                setPage(1);
              }}
              placeholder="Tìm theo tên, email, số điện thoại..."
              leftIcon={<Search size={16} />}
              size="sm"
              containerClassName="w-full sm:w-72"
              fullWidth
            />
            <div className="flex flex-wrap items-center gap-1.5" role="group" aria-label="Lọc trạng thái tài khoản">
              {([
                ['all', 'Tất cả'],
                ['active', 'Đang hoạt động'],
                ['blocked', 'Đã khóa'],
              ] as const).map(([value, label]) => (
                <button
                  key={value}
                  type="button"
                  aria-pressed={statusFilter === value}
                  onClick={() => {
                    setStatusFilter(value);
                    setPage(1);
                  }}
                  className={`rounded-full border px-3 py-1.5 text-xs font-semibold transition ${
                    statusFilter === value
                      ? 'border-orange-500 bg-orange-500 text-white shadow-xs'
                      : 'border-slate-200 bg-white text-slate-600 hover:border-orange-300'
                  }`}
                >
                  {label}
                </button>
              ))}
            </div>
          </div>
          <span className="text-xs font-semibold text-slate-500">
            {result?.meta.totalCount ?? 0} tài khoản
          </span>
        </div>

        {loading ? (
          <LoadingState message="Đang tải danh sách tài khoản..." />
        ) : !result?.data?.length ? (
          <EmptyState
            icon={Users}
            title="Không tìm thấy tài khoản nào"
            description="Thử thay đổi từ khóa tìm kiếm hoặc bộ lọc trạng thái."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[880px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Người dùng</th>
                  <th className="px-5 py-3.5">Liên hệ</th>
                  <th className="px-5 py-3.5">Vai trò</th>
                  <th className="px-5 py-3.5">Đơn hàng</th>
                  <th className="px-5 py-3.5">Đã chi</th>
                  <th className="px-5 py-3.5">Trạng thái</th>
                  <th className="px-5 py-3.5 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {result.data.map((user) => {
                  const isProcessing = processingId === user.id;
                  return (
                    <tr key={user.id} className="transition-colors hover:bg-orange-50/30">
                      <td className="px-5 py-3.5">
                        <div className="flex min-w-0 items-center gap-3">
                          {user.avatarUrl ? (
                            <img src={getImageUrl(user.avatarUrl)} alt="" className="h-10 w-10 shrink-0 rounded-xl border border-slate-200 object-cover" />
                          ) : (
                            <span aria-hidden="true" className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-orange-100 text-sm font-bold text-orange-700">
                              {user.fullName.trim().charAt(0).toUpperCase() || '?'}
                            </span>
                          )}
                          <div className="min-w-0">
                            <p className="truncate font-semibold text-slate-900">{user.fullName}</p>
                            <p className="mt-0.5 truncate text-xs text-slate-500">{user.email}</p>
                          </div>
                        </div>
                      </td>

                      <td className="px-5 py-3.5 text-xs text-slate-600">{user.phone || 'Chưa cập nhật'}</td>

                      <td className="px-5 py-3.5">
                        <div className="flex flex-wrap gap-1">
                          {user.roles?.map((role) => (
                            <span
                              key={role}
                              className="rounded-full bg-orange-50 px-2.5 py-0.5 text-[11px] font-semibold text-orange-700 ring-1 ring-orange-200/70"
                            >
                              {role}
                            </span>
                          ))}
                        </div>
                      </td>

                      <td className="px-5 py-3.5 font-semibold tabular-nums text-slate-800">{user.totalOrders}</td>

                      <td className="px-5 py-3.5 font-bold tabular-nums text-slate-900">
                        {money.format(user.totalSpent)}
                      </td>

                      <td className="px-5 py-3.5">
                        <span
                          className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold ${
                            user.isActive
                              ? 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70'
                              : 'bg-red-50 text-red-700 ring-1 ring-red-200/70'
                          }`}
                        >
                          {user.isActive ? 'Hoạt động' : 'Đã khóa'}
                        </span>
                      </td>

                      <td className="px-5 py-3.5 text-right">
                        <div className="inline-flex items-center gap-1">
                          <button
                            type="button"
                            disabled={isProcessing}
                            onClick={() => { setSelectedUserId(user.id); setIsEditing(false); setAvatarFile(null); }}
                            title="Xem chi tiết tài khoản"
                            aria-label={`Xem tài khoản ${user.fullName}`}
                            className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-sky-300 hover:bg-sky-50 hover:text-sky-700 disabled:opacity-40"
                          >
                            <Eye size={15} />
                          </button>
                          <button
                            type="button"
                            disabled={isProcessing}
                            onClick={() => setConfirmingUser(user)}
                            title={user.isActive ? 'Khóa tài khoản' : 'Mở khóa tài khoản'}
                            className={`rounded-xl border border-slate-200 bg-white p-2 transition disabled:opacity-40 ${
                              user.isActive
                                ? 'text-slate-600 hover:border-amber-300 hover:bg-amber-50 hover:text-amber-700'
                                : 'text-emerald-600 hover:border-emerald-300 hover:bg-emerald-50'
                            }`}
                          >
                            {user.isActive ? <Lock size={15} /> : <Unlock size={15} />}
                          </button>
                          <button
                            type="button"
                            disabled={isProcessing}
                            onClick={() => setDeletingUser(user)}
                            title="Xóa tài khoản"
                            aria-label={`Xóa tài khoản ${user.fullName}`}
                            className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-red-200 hover:bg-red-50 hover:text-red-600 disabled:opacity-40"
                          >
                            <Trash2 size={15} />
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        <PaginationBar
          page={page}
          totalPages={result?.meta?.totalPages || 1}
          totalCount={result?.meta?.totalCount}
          itemLabel="tài khoản"
          onPageChange={setPage}
        />
      </Panel>

      <AdminModal
        open={Boolean(selectedUserId)}
        onClose={() => { setSelectedUserId(null); setIsEditing(false); setAvatarFile(null); }}
        title={isEditing ? 'Chỉnh sửa tài khoản' : 'Chi tiết tài khoản'}
        description={selectedUser?.email ?? 'Thông tin và hoạt động của tài khoản'}
        size="lg"
      >
        {detailLoading ? (
          <p className="py-8 text-center text-sm text-slate-500">Đang tải thông tin...</p>
        ) : selectedUser ? (
          isEditing ? (
            <form onSubmit={handleSaveUser} className="space-y-4">
              <Input label="Họ và tên" required minLength={2} maxLength={100} value={editFullName} onChange={(event) => setEditFullName(event.target.value)} fullWidth />
              <Input label="Email" type="email" required maxLength={254} value={selectedUser.email} disabled helperText="Email đăng nhập không thể thay đổi tại đây." fullWidth />
              <Input label="Số điện thoại" type="tel" required maxLength={15} value={editPhone} onChange={(event) => setEditPhone(event.target.value)} fullWidth />
              <label className="block text-sm font-medium text-slate-700">
                Ảnh đại diện
                <input type="file" accept="image/*" onChange={(event) => setAvatarFile(event.target.files?.[0] ?? null)} className="mt-1 block w-full rounded-lg border border-slate-200 bg-white p-2 text-sm text-slate-600 file:mr-3 file:rounded-md file:border-0 file:bg-orange-50 file:px-3 file:py-1.5 file:font-semibold file:text-orange-700" />
              </label>
              {detailError && <p role="alert" className="text-sm text-red-600">{detailError}</p>}
              <div className="flex justify-end gap-2 pt-2">
                <button type="button" onClick={() => { setIsEditing(false); setAvatarFile(null); }} disabled={isSaving} className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 px-4 py-2 text-sm font-medium text-slate-600 hover:bg-slate-50 disabled:opacity-50"><X size={15} /> Hủy</button>
                <Button type="submit" size="md" isLoading={isSaving}>Lưu thay đổi</Button>
              </div>
            </form>
          ) : (
            <div className="space-y-6">
              {detailError && <p role="alert" className="text-sm text-red-600">{detailError}</p>}
              <div className="flex flex-wrap items-center gap-4">
                <img src={getImageUrl(selectedUser.avatarUrl)} alt="" className="h-16 w-16 rounded-full border border-slate-200 object-cover" />
                <div>
                  <h3 className="text-lg font-semibold text-slate-900">{selectedUser.fullName}</h3>
                  <div className="mt-1 flex flex-wrap gap-1.5">
                    {selectedUser.roles.map((role) => <span key={role} className="rounded-full bg-orange-50 px-2.5 py-1 text-xs font-semibold text-orange-700">{role}</span>)}
                  </div>
                </div>
                <button type="button" onClick={() => setIsEditing(true)} title="Chỉnh sửa tài khoản" aria-label="Chỉnh sửa tài khoản" className="ml-auto rounded-lg border border-slate-200 p-2 text-slate-600 hover:bg-slate-50"><Pencil size={16} /></button>
              </div>
              {selectedUser.roles.some((role) => role === 'Shipper' || role === 'RestaurantOwner') && (
                <div className="border-y border-slate-100 py-4">
                  <h4 className="text-sm font-semibold text-slate-800">Quyền kinh doanh</h4>
                  <p className="mt-1 text-xs text-slate-500">Thu hồi quyền này không khóa tài khoản; người dùng vẫn có thể sử dụng quyền Khách hàng.</p>
                  <div className="mt-3 flex flex-wrap gap-2">
                    {(['Shipper', 'RestaurantOwner'] as const).filter((role) => selectedUser.roles.includes(role)).map((role) => (
                      <button key={role} type="button" onClick={() => { setRestrictingRole(role); setRestrictionReason(''); }} className="inline-flex items-center gap-1.5 rounded-lg border border-red-200 px-3 py-2 text-xs font-semibold text-red-700 hover:bg-red-50">
                        <ShieldOff size={14} /> Thu hồi {role === 'Shipper' ? 'Shipper' : 'chủ nhà hàng'}
                      </button>
                    ))}
                  </div>
                </div>
              )}
              <div className="grid gap-4 sm:grid-cols-2">
                <DetailField icon={<Mail size={15} />} label="Email" value={selectedUser.email} />
                <DetailField icon={<Phone size={15} />} label="Điện thoại" value={selectedUser.phone || 'Chưa cập nhật'} />
                <DetailField icon={<CalendarDays size={15} />} label="Ngày tạo" value={formatDate(selectedUser.createdAt)} />
                <DetailField icon={<CalendarDays size={15} />} label="Đăng nhập gần nhất" value={formatDate(selectedUser.lastLogin)} />
                <DetailField label="Đơn hàng" value={String(selectedUser.totalOrders)} />
                <DetailField label="Tổng chi tiêu" value={money.format(selectedUser.totalSpent)} />
              </div>
              <div>
                <h4 className="mb-2 text-sm font-semibold text-slate-800">Đơn hàng gần đây</h4>
                {selectedUser.recentOrders.length ? (
                  <div className="divide-y divide-slate-100 border-y border-slate-100">
                    {selectedUser.recentOrders.map((order) => (
                      <div key={order.orderId} className="flex flex-wrap items-center justify-between gap-2 py-2.5 text-sm">
                        <span className="font-medium text-slate-800">{order.orderCode}</span>
                        <span className="text-slate-600">{money.format(order.amount)}</span>
                        <span className="text-xs text-slate-500">{formatDate(order.createdAt)}</span>
                      </div>
                    ))}
                  </div>
                ) : <p className="text-sm text-slate-500">Chưa có đơn hàng.</p>}
              </div>
            </div>
          )
        ) : detailError ? (
          <p role="alert" className="py-6 text-sm text-red-600">{detailError}</p>
        ) : null}
      </AdminModal>
      <AdminModal
        open={Boolean(restrictingRole)}
        onClose={() => { if (!isRestrictingRole) setRestrictingRole(null); }}
        title="Thu hồi quyền truy cập?"
        description={selectedUser?.fullName}
      >
        <form onSubmit={handleSuspendRole} className="space-y-4">
          <p className="text-sm text-slate-600">
            Người dùng sẽ mất quyền {restrictingRole === 'Shipper' ? 'Shipper' : 'chủ nhà hàng'} và chỉ còn quyền khách hàng. Họ có thể gửi khiếu nại để admin xem xét.
          </p>
          <label className="block text-sm font-medium text-slate-700">
            Lý do thu hồi quyền
            <textarea required minLength={5} maxLength={500} value={restrictionReason} onChange={(event) => setRestrictionReason(event.target.value)} rows={4} className="mt-1 w-full rounded-lg border border-slate-200 p-3 text-sm outline-none focus:border-orange-500" />
          </label>
          {detailError && <p role="alert" className="text-sm text-red-600">{detailError}</p>}
          <div className="flex justify-end gap-2">
            <button type="button" disabled={isRestrictingRole} onClick={() => setRestrictingRole(null)} className="rounded-lg border border-slate-200 px-4 py-2 text-sm font-medium text-slate-600 disabled:opacity-50">Hủy</button>
            <Button type="submit" variant="danger" isLoading={isRestrictingRole} disabled={restrictionReason.trim().length < 5}>Thu hồi quyền</Button>
          </div>
        </form>
      </AdminModal>
      <ConfirmationModal
        open={Boolean(confirmingUser)}
        title={confirmingUser?.isActive ? 'Khóa tài khoản?' : 'Mở khóa tài khoản?'}
        description={confirmingUser?.isActive
          ? `Tài khoản ${confirmingUser.fullName} sẽ không thể đăng nhập cho đến khi được mở khóa.`
          : `Cho phép ${confirmingUser?.fullName} tiếp tục đăng nhập và sử dụng tài khoản?`}
        confirmLabel={confirmingUser?.isActive ? 'Khóa tài khoản' : 'Mở khóa'}
        tone={confirmingUser?.isActive ? 'danger' : 'primary'}
        isLoading={Boolean(confirmingUser && processingId === confirmingUser.id)}
        onCancel={() => setConfirmingUser(null)}
        onConfirm={() => {
          if (confirmingUser) return handleToggleUser(confirmingUser);
        }}
      />
      <ConfirmationModal
        open={Boolean(deletingUser)}
        title="Xóa tài khoản?"
        description={`Tài khoản ${deletingUser?.fullName ?? ''} sẽ bị vô hiệu hóa và không thể đăng nhập.`}
        confirmLabel="Xóa tài khoản"
        tone="danger"
        isLoading={Boolean(deletingUser && processingId === deletingUser.id)}
        onCancel={() => setDeletingUser(null)}
        onConfirm={() => {
          if (deletingUser) return handleDeleteUser(deletingUser);
        }}
      />
    </AdminLayout>
  );
}

function formatDate(value: string | null) {
  return value ? new Intl.DateTimeFormat('vi-VN', { dateStyle: 'medium' }).format(new Date(value)) : 'Chưa đăng nhập';
}

function DetailField({ icon, label, value }: { icon?: React.ReactNode; label: string; value: string }) {
  return (
    <div className="min-w-0 rounded-xl border border-slate-100 bg-slate-50/70 p-3">
      <p className="flex items-center gap-1.5 text-[11px] font-semibold uppercase tracking-wider text-slate-400">{icon}{label}</p>
      <p className="mt-1 break-words text-sm font-semibold text-slate-800">{value}</p>
    </div>
  );
}