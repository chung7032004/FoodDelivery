import { FormEvent, useEffect, useState } from 'react';
import { BarChart3, ChevronRight, ClipboardList, Clock3, MapPin, PackageOpen, Pencil, Phone, Power, RefreshCw, Store } from 'lucide-react';
import { Link } from 'react-router-dom';
import { AdminModal } from '@/components/admin/AdminModal';
import { AddressMapPicker } from '@/components/account/AddressMapPicker';
import { RestaurantLayout } from './RestaurantLayout';
import { LoadingState, PageHeader, Panel } from '@/components/admin/AdminUI';
import Input, { type InputProps } from '@/components/ui/Input';
import { RestaurantProfile, restaurantService } from '@/services/restaurant.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { appToast, getApiErrorMessage } from '@/utils/toast';

const emptyProfile: Omit<RestaurantProfile, 'id' | 'isOpen' | 'closingMessage'> = {
  name: '',
  address: '',
  phone: '',
  openTime: '08:00',
  closeTime: '22:00',
  latitude: 0,
  longitude: 0,
};

const timeValue = (value: string) => value.slice(0, 5);
const timeSpanValue = (value: string) => `${timeValue(value)}:00`;

function getErrorMessage(error: unknown) {
  if (error instanceof Error) return error.message;
  if (typeof error === 'object' && error !== null && 'message' in error && typeof error.message === 'string') {
    return error.message;
  }
  return 'Không thể cập nhật thông tin nhà hàng.';
}

export default function RestaurantManagementPage() {
  const [profile, setProfile] = useState<RestaurantProfile | null>(null);
  const [form, setForm] = useState(emptyProfile);
  const [closeMessage, setCloseMessage] = useState('');
  const [editOpen, setEditOpen] = useState(false);
  const [editError, setEditError] = useState('');
  const [closeOpen, setCloseOpen] = useState(false);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  // Tải thông tin nhà hàng
  async function loadProfile(isMounted = true) {
    setLoading(true);
    setError('');
    try {
      const result = await restaurantService.getProfile();
      if (!result.isSuccess || !result.data) {
        throw new Error(result.message ?? 'Không thể tải thông tin nhà hàng.');
      }

      if (isMounted) {
        setProfile(result.data);
        setForm({
          ...result.data,
          openTime: timeValue(result.data.openTime),
          closeTime: timeValue(result.data.closeTime),
        });
      }
    } catch (loadError) {
      if (isMounted) {
        setError(getErrorMessage(loadError));
      }
    } finally {
      if (isMounted) setLoading(false);
    }
  }

  useEffect(() => {
    let isSubscribed = true;
    void loadProfile(isSubscribed);
    return () => {
      isSubscribed = false;
    };
  }, []);

  useRealtimeRefresh(['restaurant'], () => {
    void loadProfile(true);
  });

  // Cập nhật thông tin hồ sơ nhà hàng
  async function handleUpdateProfile(event: FormEvent) {
    event.preventDefault();
    if (!form.name.trim() || !form.address.trim()) {
      setEditError('Vui lòng nhập tên và địa chỉ nhà hàng.');
      return;
    }
    if (!/^0\d{9}$/.test(form.phone.trim())) {
      setEditError('Số điện thoại phải gồm 10 chữ số và bắt đầu bằng 0.');
      return;
    }
    if (
      !Number.isFinite(form.latitude)
      || !Number.isFinite(form.longitude)
      || form.latitude < -90
      || form.latitude > 90
      || form.longitude < -180
      || form.longitude > 180
    ) {
      setEditError('Hãy chọn vị trí nhà hàng hợp lệ trên bản đồ trước khi lưu.');
      return;
    }
    if (form.openTime === form.closeTime) {
      setEditError('Giờ mở cửa và giờ đóng cửa không được trùng nhau.');
      return;
    }

    setEditError('');
    setSaving(true);
    try {
      const result = await restaurantService.updateProfile({
        ...form,
        name: form.name.trim(),
        address: form.address.trim(),
        phone: form.phone.trim(),
        openTime: timeSpanValue(form.openTime),
        closeTime: timeSpanValue(form.closeTime),
      });
      if (result.data && typeof result.data === 'object' && 'isSuccess' in result.data && !result.data.isSuccess) {
        throw new Error('Không thể cập nhật thông tin nhà hàng.');
      }
      setEditOpen(false);
      appToast.success('Đã cập nhật thông tin nhà hàng.');
      invalidateTopics(['restaurant', 'catalog', 'admin']);
      await loadProfile();
    } catch (updateError) {
      const message = getApiErrorMessage(updateError, 'Không thể cập nhật thông tin nhà hàng.');
      setEditError(message);
      appToast.error(message);
    } finally {
      setSaving(false);
    }
  }

  // Đổi trạng thái Đóng / Mở cửa
  async function handleChangeStatus() {
    setSaving(true);
    setError('');
    try {
      if (profile?.isOpen) {
        await restaurantService.close(closeMessage);
        setCloseOpen(false);
        appToast.info('Nhà hàng đã tạm đóng nhận đơn.');
      } else {
        await restaurantService.open();
        appToast.success('Nhà hàng đã mở cửa nhận đơn.');
      }
      invalidateTopics(['restaurant', 'catalog', 'admin']);
      await loadProfile();
    } catch (statusError) {
      const message = getApiErrorMessage(statusError, 'Không thể cập nhật trạng thái nhận đơn.');
      setError(message);
      appToast.error(message);
    } finally {
      setSaving(false);
    }
  }

  return (
    <RestaurantLayout>
      <PageHeader
        eyebrow="Không gian nhà hàng"
        accent="sky"
        title="Quản lý nhà hàng"
        description="Cập nhật thông tin, theo dõi doanh thu, giờ hoạt động và trạng thái nhận đơn."
        action={
          <>
            <button
              type="button"
              onClick={() => void loadProfile()}
              disabled={loading}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-sky-300 hover:text-sky-700 disabled:opacity-50"
            >
              <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
              Tải lại
            </button>
            <button
              type="button"
              onClick={() => {
                setEditError('');
                setEditOpen(true);
              }}
              disabled={!profile || loading}
              className="inline-flex items-center gap-2 rounded-xl bg-sky-600 px-4 py-2.5 text-xs font-bold text-white shadow-sm shadow-sky-600/20 transition hover:bg-sky-700 disabled:opacity-50"
            >
              <Pencil size={15} />
              Chỉnh sửa quán
            </button>
          </>
        }
      />

      {error && (
        <div role="alert" className="mb-5 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          <span>{error}</span>
          <button type="button" onClick={() => void loadProfile()} disabled={loading} className="inline-flex items-center gap-2 font-bold underline disabled:opacity-50">
            <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
            Tải lại
          </button>
        </div>
      )}

      {loading ? (
        <Panel>
          <LoadingState message="Đang tải thông tin nhà hàng..." />
        </Panel>
      ) : (
        profile && (
          <>
            {/* Các thẻ thông tin chính */}
            <div className="mb-6 grid gap-4 md:grid-cols-3">
              <InfoCard icon={Store} label="Nhà hàng" value={profile.name} />
              <InfoCard icon={MapPin} label="Địa chỉ" value={profile.address} />
              <InfoCard icon={Phone} label="Số điện thoại" value={profile.phone} />
            </div>

            <div className="mb-6 grid gap-4 sm:grid-cols-3">
              <Link to="/restaurant" className="group flex items-center justify-between gap-4 rounded-2xl border border-slate-200/80 bg-white p-5 shadow-sm transition hover:-translate-y-0.5 hover:border-sky-300 hover:shadow-md">
                <div className="flex items-center gap-3.5">
                  <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-600 ring-1 ring-emerald-100">
                    <BarChart3 size={20} />
                  </span>
                  <div>
                    <p className="font-display text-base font-bold text-slate-900">Doanh thu & Lợi nhuận</p>
                    <p className="mt-0.5 text-xs text-slate-500">Biểu đồ lãi gộp, top món, giờ cao điểm & xuất Excel/PDF.</p>
                  </div>
                </div>
                <ChevronRight size={18} className="text-slate-400 transition group-hover:translate-x-0.5 group-hover:text-sky-600" />
              </Link>
              <Link to="/restaurant/orders" className="group flex items-center justify-between gap-4 rounded-2xl border border-slate-200/80 bg-white p-5 shadow-sm transition hover:-translate-y-0.5 hover:border-sky-300 hover:shadow-md">
                <div className="flex items-center gap-3.5">
                  <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-sky-50 text-sky-600 ring-1 ring-sky-100">
                    <ClipboardList size={20} />
                  </span>
                  <div>
                    <p className="font-display text-base font-bold text-slate-900">Quản lý đơn hàng</p>
                    <p className="mt-0.5 text-xs text-slate-500">Xác nhận, chế biến và bàn giao đơn cho shipper.</p>
                  </div>
                </div>
                <ChevronRight size={18} className="text-slate-400 transition group-hover:translate-x-0.5 group-hover:text-sky-600" />
              </Link>
              <Link to="/restaurant/menu" className="group flex items-center justify-between gap-4 rounded-2xl border border-slate-200/80 bg-white p-5 shadow-sm transition hover:-translate-y-0.5 hover:border-sky-300 hover:shadow-md">
                <div className="flex items-center gap-3.5">
                  <span className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-orange-50 text-orange-600 ring-1 ring-orange-100">
                    <PackageOpen size={20} />
                  </span>
                  <div>
                    <p className="font-display text-base font-bold text-slate-900">Quản lý thực đơn</p>
                    <p className="mt-0.5 text-xs text-slate-500">Thêm, sửa, cập nhật giá vốn hoặc nhập Excel.</p>
                  </div>
                </div>
                <ChevronRight size={18} className="text-slate-400 transition group-hover:translate-x-0.5 group-hover:text-sky-600" />
              </Link>
            </div>

            {/* Trạng thái & Giờ hoạt động */}
            <div className="grid gap-6 lg:grid-cols-[1.1fr_0.9fr]">
              <Panel
                title="Trạng thái nhận đơn"
                subtitle="Thay đổi trạng thái hiển thị của nhà hàng"
              >
                <div className="p-5">
                  <div
                    className={`mb-5 flex items-center gap-4 rounded-2xl p-5 ${
                      profile.isOpen ? 'bg-emerald-50/70' : 'bg-slate-100'
                    }`}
                  >
                    <span
                      className={`flex h-12 w-12 shrink-0 items-center justify-center rounded-full shadow-sm ${
                        profile.isOpen ? 'bg-emerald-500 text-white' : 'bg-slate-400 text-white'
                      }`}
                    >
                      <Power size={22} />
                    </span>
                    <div>
                      <p
                        className={`font-display text-xl font-bold ${
                          profile.isOpen ? 'text-emerald-700' : 'text-slate-700'
                        }`}
                      >
                        {profile.isOpen ? 'Đang mở cửa' : 'Đang đóng cửa'}
                      </p>
                      <p className="mt-1 text-sm text-muted">
                        {profile.closingMessage ||
                          (profile.isOpen
                            ? 'Nhà hàng đang nhận đơn.'
                            : 'Nhà hàng tạm thời không nhận đơn.')}
                      </p>
                    </div>
                  </div>

                  <button
                    onClick={() => (profile.isOpen ? setCloseOpen(true) : void handleChangeStatus())}
                    disabled={saving}
                    className={`w-full rounded-xl px-4 py-3 text-sm font-bold text-white transition shadow-sm disabled:opacity-50 ${
                      profile.isOpen
                        ? 'bg-slate-800 hover:bg-slate-950'
                        : 'bg-emerald-600 hover:bg-emerald-700'
                    }`}
                  >
                    {saving
                      ? 'Đang cập nhật...'
                      : profile.isOpen
                      ? 'Đóng nhận đơn'
                      : 'Mở nhận đơn'}
                  </button>
                </div>
              </Panel>

              <Panel title="Giờ hoạt động" subtitle="Khung giờ hiển thị cho khách">
                <div className="space-y-4 p-5">
                  <div className="flex items-center justify-between rounded-xl bg-orange-50/80 p-4">
                    <span className="flex items-center gap-3 text-sm font-semibold text-slate-700">
                      <Clock3 size={19} className="text-orange-600" />
                      Giờ mở cửa
                    </span>
                    <strong className="font-display text-base text-slate-900">
                      {timeValue(profile.openTime)}
                    </strong>
                  </div>
                  <div className="flex items-center justify-between rounded-xl bg-sky-50/80 p-4">
                    <span className="flex items-center gap-3 text-sm font-semibold text-slate-700">
                      <Clock3 size={19} className="text-sky-600" />
                      Giờ đóng cửa
                    </span>
                    <strong className="font-display text-base text-slate-900">
                      {timeValue(profile.closeTime)}
                    </strong>
                  </div>
                </div>
              </Panel>
            </div>
          </>
        )
      )}

      {/* Modal Chỉnh sửa nhà hàng */}
      <AdminModal
        open={editOpen}
        onClose={() => setEditOpen(false)}
        title="Chỉnh sửa nhà hàng"
        description="Thông tin này được dùng trên trang khách hàng."
        size="lg"
      >
        <form onSubmit={handleUpdateProfile} className="space-y-4">
          {editError && (
            <div role="alert" className="rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
              {editError}
            </div>
          )}
          <Field
            label="Tên nhà hàng"
            value={form.name}
            onChange={(name) => setForm({ ...form, name })}
            required
          />
          <div>
            <label className="mb-2 block text-sm font-medium text-slate-700">
              Địa chỉ và vị trí nhà hàng <span className="text-red-500">*</span>
            </label>
            <AddressMapPicker
              address={form.address}
              position={Number.isFinite(form.latitude) && Number.isFinite(form.longitude)
                ? { lat: form.latitude, lng: form.longitude }
                : null}
              onAddressInput={(address) => setForm((current) => ({
                ...current,
                address,
                latitude: Number.NaN,
                longitude: Number.NaN,
              }))}
              onAddressSelected={(address, coordinates) => setForm((current) => ({
                ...current,
                address,
                latitude: coordinates.lat,
                longitude: coordinates.lng,
              }))}
              onPositionSelected={(coordinates) => setForm((current) => ({
                ...current,
                latitude: coordinates.lat,
                longitude: coordinates.lng,
              }))}
            />
          </div>
          <Field
            label="Số điện thoại"
            value={form.phone}
            onChange={(phone) => setForm({ ...form, phone })}
            required
          />

          <div className="grid gap-4 sm:grid-cols-2">
            <Field
              label="Giờ mở cửa"
              type="time"
              value={form.openTime}
              onChange={(openTime) => setForm({ ...form, openTime })}
              required
            />
            <Field
              label="Giờ đóng cửa"
              type="time"
              value={form.closeTime}
              onChange={(closeTime) => setForm({ ...form, closeTime })}
              required
            />
          </div>

          <ModalActions onCancel={() => setEditOpen(false)} saving={saving} />
        </form>
      </AdminModal>

      {/* Modal Đóng nhận đơn */}
      <AdminModal
        open={closeOpen}
        onClose={() => setCloseOpen(false)}
        title="Đóng nhận đơn"
        description="Khách hàng sẽ thấy nhà hàng đang tạm đóng cửa."
      >
        <div className="space-y-4">
          <Field
            label="Lý do đóng cửa"
            value={closeMessage}
            onChange={setCloseMessage}
          />
          <ModalActions
            onCancel={() => setCloseOpen(false)}
            saving={saving}
            submitLabel="Xác nhận đóng"
            onSubmit={handleChangeStatus}
          />
        </div>
      </AdminModal>
    </RestaurantLayout>
  );
}

/* Thẻ thông tin nhanh */
function InfoCard({
  icon: Icon,
  label,
  value,
}: {
  icon: typeof Store;
  label: string;
  value: string;
}) {
  return (
    <div className="rounded-2xl border border-border bg-surface p-5 shadow-sm transition hover:shadow-md">
      <Icon size={20} className="mb-3 text-orange-600" />
      <p className="text-xs font-semibold uppercase tracking-wider text-muted">{label}</p>
      <p className="mt-1 truncate font-display text-lg font-bold text-foreground">{value}</p>
    </div>
  );
}

/* Trường nhập liệu */
function Field({
  label,
  value,
  onChange,
  type = 'text',
  required = false,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  type?: InputProps['type'];
  required?: boolean;
}) {
  return (
    <Input
        label={label}
        required={required}
        type={type}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        fullWidth
      />
  );
}

/* Nút hành động cho Modal */
function ModalActions({
  onCancel,
  saving,
  submitLabel = 'Lưu thay đổi',
  onSubmit,
}: {
  onCancel: () => void;
  saving: boolean;
  submitLabel?: string;
  onSubmit?: () => void;
}) {
  return (
    <div className="mt-6 flex justify-end gap-2">
      <button
        type="button"
        onClick={onCancel}
        className="rounded-xl border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 transition hover:bg-slate-100"
      >
        Hủy
      </button>
      <button
        type={onSubmit ? 'button' : 'submit'}
        onClick={onSubmit}
        disabled={saving}
        className="rounded-xl bg-orange-500 px-4 py-2 text-sm font-bold text-white transition hover:bg-orange-600 disabled:opacity-50"
      >
        {saving ? 'Đang lưu...' : submitLabel}
      </button>
    </div>
  );
}