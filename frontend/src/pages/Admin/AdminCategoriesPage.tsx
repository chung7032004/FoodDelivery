import { FormEvent, useCallback, useEffect, useMemo, useState } from 'react';
import { Boxes, ChartBarStacked, ImageIcon, Pencil, Plus, RefreshCw, Search, Trash2 } from 'lucide-react';
import { AdminLayout } from './AdminLayout';
import { AdminModal } from '@/components/admin/AdminModal';
import { ConfirmationModal } from '@/components/modals/ConfirmationModal';
import { EmptyState, LoadingState, PageHeader, Panel } from '@/components/admin/AdminUI';
import Input, { type InputProps } from '@/components/ui/Input';
import { categoryService, CategoryResponse } from '@/services/category.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { getImageUrl } from '@/utils/image';
import { appToast, getApiErrorMessage } from '@/utils/toast';

type CategoryForm = {
  name: string;
  description: string;
  displayOrder: number;
  imageFile: File | null;
  imagePreview: string | null;
};

const emptyForm: CategoryForm = {
  name: '',
  description: '',
  displayOrder: 0,
  imageFile: null,
  imagePreview: null,
};

export default function AdminCategoriesPage() {
  const [items, setItems] = useState<CategoryResponse[]>([]);
  const [search, setSearch] = useState('');
  const [form, setForm] = useState<CategoryForm>(emptyForm);
  const [editing, setEditing] = useState<CategoryResponse | null>(null);
  const [deleting, setDeleting] = useState<CategoryResponse | null>(null);
  const [showForm, setShowForm] = useState(false);
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const load = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const result = await categoryService.getAll({ page: 1, pageSize: 100 });
      setItems(result.data?.data || []);
    } catch (err) {
      setError(getApiErrorMessage(err, 'Không thể tải danh sách danh mục.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useRealtimeRefresh(['catalog', 'admin'], () => {
    void load();
  });

  const filteredItems = useMemo(() => {
    const keyword = search.trim().toLowerCase();
    if (!keyword) return items;
    return items.filter(
      (item) =>
        item.name.toLowerCase().includes(keyword) ||
        (item.description ?? '').toLowerCase().includes(keyword)
    );
  }, [items, search]);

  function openForm(category?: CategoryResponse) {
    setEditing(category || null);
    setForm(
      category
        ? {
            name: category.name,
            description: category.description || '',
            displayOrder: category.displayOrder,
            imageFile: null,
            imagePreview: category.imageUrl ? getImageUrl(category.imageUrl) : null,
          }
        : emptyForm
    );
    setShowForm(true);
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    setSubmitting(true);
    setError('');
    try {
      const formData = new FormData();
      formData.append('name', form.name.trim());
      formData.append('description', form.description.trim());
      formData.append('displayOrder', String(form.displayOrder));

      if (form.imageFile) {
        formData.append('imageFile', form.imageFile);
      }

      if (editing) {
        await categoryService.update(editing.id, formData);
        appToast.success(`Đã cập nhật danh mục "${form.name.trim()}".`);
      } else {
        await categoryService.create(formData);
        appToast.success(`Đã thêm danh mục "${form.name.trim()}".`);
      }
      setShowForm(false);
      invalidateTopics(['catalog', 'admin']);
      await load();
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể lưu danh mục.');
      setError(message);
      appToast.error(message);
    } finally {
      setSubmitting(false);
    }
  }

  async function confirmRemove(category: CategoryResponse) {
    setSubmitting(true);
    try {
      await categoryService.remove(category.id);
      setDeleting(null);
      appToast.success(`Đã xóa danh mục "${category.name}".`);
      invalidateTopics(['catalog', 'admin']);
      await load();
    } catch (err) {
      const message = getApiErrorMessage(err, 'Không thể xóa danh mục.');
      setError(message);
      appToast.error(message);
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <AdminLayout>
      <PageHeader
        eyebrow="Thực đơn hệ thống"
        title="Quản lý Danh mục"
        description="Tổ chức, sắp xếp thứ tự hiển thị và ảnh đại diện cho các nhóm món ăn."
        action={
          <>
            <button
              type="button"
              onClick={() => void load()}
              disabled={loading}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:border-orange-300 hover:text-orange-700 disabled:opacity-50"
            >
              <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
              Tải lại
            </button>
            <button
              type="button"
              onClick={() => openForm()}
              className="inline-flex items-center gap-2 rounded-xl bg-orange-500 px-4 py-2.5 text-xs font-bold text-white shadow-sm shadow-orange-500/20 transition hover:bg-orange-600"
            >
              <Plus size={16} />
              Thêm danh mục
            </button>
          </>
        }
      />

      {error && (
        <div role="alert" className="mb-4 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          {error}
        </div>
      )}

      <Panel>
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 bg-slate-50/50 p-4">
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Tìm danh mục theo tên hoặc mô tả..."
            leftIcon={<Search size={16} />}
            size="sm"
            containerClassName="w-full sm:w-80"
            fullWidth
          />
          <span className="text-xs font-semibold text-slate-500">
            {filteredItems.length} danh mục
          </span>
        </div>

        {loading ? (
          <LoadingState message="Đang tải danh mục..." />
        ) : filteredItems.length === 0 ? (
          <EmptyState
            icon={Boxes}
            title="Chưa có danh mục nào"
            description="Bấm Thêm danh mục để tạo nhóm món ăn mới."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[650px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Ảnh</th>
                  <th className="px-5 py-3.5">Tên danh mục</th>
                  <th className="px-5 py-3.5">Mô tả</th>
                  <th className="px-5 py-3.5">Thứ tự</th>
                  <th className="px-5 py-3.5 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filteredItems.map((category) => (
                  <tr key={category.id} className="transition-colors hover:bg-orange-50/30">
                    <td className="px-5 py-3.5">
                      <div className="flex h-11 w-11 items-center justify-center overflow-hidden rounded-xl border border-slate-200 bg-slate-50 text-slate-400">
                        {category.imageUrl ? (
                          <img
                            src={getImageUrl(category.imageUrl)}
                            alt={category.name}
                            className="h-full w-full object-cover"
                          />
                        ) : (
                          <ChartBarStacked size={18} />
                        )}
                      </div>
                    </td>
                    <td className="px-5 py-3.5 font-semibold text-slate-900">{category.name}</td>
                    <td className="px-5 py-3.5 text-slate-500">
                      {category.description || 'Chưa có mô tả'}
                    </td>
                    <td className="px-5 py-3.5">
                      <span className="inline-flex rounded-lg bg-slate-100 px-2.5 py-1 text-xs font-bold tabular-nums text-slate-700">
                        {category.displayOrder}
                      </span>
                    </td>
                    <td className="px-5 py-3.5 text-right">
                      <div className="inline-flex items-center gap-1.5">
                        <button
                          type="button"
                          onClick={() => openForm(category)}
                          title="Sửa"
                          className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-orange-300 hover:bg-orange-50 hover:text-orange-600"
                        >
                          <Pencil size={15} />
                        </button>
                        <button
                          type="button"
                          onClick={() => setDeleting(category)}
                          title="Xóa"
                          className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-red-200 hover:bg-red-50 hover:text-red-600"
                        >
                          <Trash2 size={15} />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      <AdminModal
        open={showForm}
        onClose={() => !submitting && setShowForm(false)}
        title={editing ? 'Sửa danh mục' : 'Thêm danh mục'}
        description="Thông tin hiển thị của nhóm món ăn trên trang chủ và thực đơn."
      >
        <form onSubmit={submit}>
          <Field
            label="Tên danh mục"
            value={form.name}
            onChange={(name) => setForm({ ...form, name })}
            required
          />
          <Field
            label="Mô tả"
            value={form.description}
            onChange={(description) => setForm({ ...form, description })}
          />
          <Field
            label="Thứ tự hiển thị"
            type="number"
            value={String(form.displayOrder)}
            onChange={(displayOrder) => setForm({ ...form, displayOrder: Number(displayOrder) })}
          />

          <div className="mt-5">
            <label className="mb-2 block text-sm font-medium text-slate-700">Ảnh danh mục</label>
            <div className="flex items-center gap-4 rounded-xl border border-dashed border-slate-300 bg-slate-50 p-3">
              <div className="flex h-20 w-20 shrink-0 items-center justify-center overflow-hidden rounded-xl border border-slate-200 bg-white text-slate-400">
                {form.imagePreview ? (
                  <img src={form.imagePreview} alt="Preview" className="h-full w-full object-cover" />
                ) : (
                  <ImageIcon size={24} />
                )}
              </div>

              <input
                type="file"
                accept="image/*"
                onChange={(e) => {
                  const file = e.target.files?.[0] || null;
                  setForm((prev) => ({
                    ...prev,
                    imageFile: file,
                    imagePreview: file ? URL.createObjectURL(file) : prev.imagePreview,
                  }));
                }}
                className="block w-full text-sm text-slate-600 file:mr-4 file:rounded-lg file:border-0 file:bg-orange-500 file:px-4 file:py-2 file:text-sm file:font-semibold file:text-white hover:file:bg-orange-600"
              />
            </div>
          </div>

          <div className="mt-6 flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setShowForm(false)}
              disabled={submitting}
              className="rounded-xl border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 transition hover:bg-slate-50"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="rounded-xl bg-orange-500 px-4 py-2 text-sm font-bold text-white transition hover:bg-orange-600 disabled:opacity-50"
            >
              {submitting ? 'Đang lưu...' : 'Lưu danh mục'}
            </button>
          </div>
        </form>
      </AdminModal>

      <ConfirmationModal
        open={Boolean(deleting)}
        title="Xóa danh mục?"
        description={
          deleting ? `Bạn có chắc chắn muốn xóa danh mục "${deleting.name}" không?` : ''
        }
        confirmLabel="Xóa danh mục"
        tone="danger"
        isLoading={submitting}
        onCancel={() => setDeleting(null)}
        onConfirm={() => {
          if (deleting) return confirmRemove(deleting);
        }}
      />
    </AdminLayout>
  );
}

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
      containerClassName="mb-4"
    />
  );
}
