import { FormEvent, useCallback, useEffect, useState } from 'react';
import { ChartBarStacked, Download, PackageOpen, Pencil, Plus, RefreshCw, Search, Trash2, Upload } from 'lucide-react';
import { RestaurantLayout } from '@/pages/Restaurant/RestaurantLayout';
import { AdminModal } from '@/components/admin/AdminModal';
import { EmptyState, LoadingState, PageHeader, Panel } from '@/components/admin/AdminUI';
import { ConfirmationModal } from '@/components/modals/ConfirmationModal';
import { categoryService, CategoryResponse } from '@/services/category.service';
import { productService } from '@/services/product.service';
import { restaurantService } from '@/services/restaurant.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import { ProductResponseDto } from '@/types/product';
import { getImageUrl } from '@/utils/image';
import { AdminLayout } from './AdminLayout';
import Input, { type InputProps } from '@/components/ui/Input';
import { appToast, getApiErrorMessage } from '@/utils/toast';

type ProductForm = {
  restaurantId: string;
  categoryId: string;
  name: string;
  description: string;
  price: string;
  costPrice: string;
  isAvailable: boolean;
  isFeatured: boolean;
  displayOrder: string;
  imageFiles: File[];
  previews: string[];
  mainImageIndex: number;
};

const emptyForm: ProductForm = {
  restaurantId: '',
  categoryId: '',
  name: '',
  description: '',
  price: '',
  costPrice: '',
  isAvailable: true,
  isFeatured: false,
  displayOrder: '0',
  imageFiles: [],
  previews: [],
  mainImageIndex: 0,
};

const money = new Intl.NumberFormat('vi-VN', {
  style: 'currency',
  currency: 'VND',
  maximumFractionDigits: 0,
});

function getErrorMessage(error: unknown, fallback: string) {
  if (error instanceof Error) return error.message;
  if (typeof error === 'object' && error !== null && 'message' in error && typeof error.message === 'string') {
    return error.message;
  }
  return fallback;
}

interface AdminProductsPageProps {
  workspace?: 'admin' | 'restaurant';
}

export default function AdminProductsPage({ workspace = 'admin' }: AdminProductsPageProps) {
  const [items, setItems] = useState<ProductResponseDto[]>([]);
  const [categories, setCategories] = useState<CategoryResponse[]>([]);
  const [restaurantId, setRestaurantId] = useState('');
  const [restaurantName, setRestaurantName] = useState('');
  const [form, setForm] = useState<ProductForm>(emptyForm);
  const [editing, setEditing] = useState<ProductResponseDto | null>(null);
  const [deletingProduct, setDeletingProduct] = useState<ProductResponseDto | null>(null);
  const [showForm, setShowForm] = useState(false);
  const [showImport, setShowImport] = useState(false);
  const [importFile, setImportFile] = useState<File | null>(null);
  const [importRestaurantId, setImportRestaurantId] = useState('');
  const [importError, setImportError] = useState('');
  const [search, setSearch] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');

  // Tải danh sách sản phẩm và danh mục
  const load = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      let currentRestaurantId: string | undefined;
      if (workspace === 'restaurant') {
        const restaurantResult = await restaurantService.getProfile();
        if (!restaurantResult.isSuccess || !restaurantResult.data) {
          throw new Error(restaurantResult.message ?? 'Không tìm thấy nhà hàng được gán cho tài khoản.');
        }
        currentRestaurantId = restaurantResult.data.id;
        setRestaurantId(currentRestaurantId);
        setRestaurantName(restaurantResult.data.name);
      }

      const [products, categoryResult] = await Promise.all([
        productService.getAll({
          searchQuery: search.trim() || undefined,
          categoryId: categoryId || undefined,
          restaurantId: currentRestaurantId,
          page: 1,
          pageSize: 100,
        }),
        categoryService.getAll({ page: 1, pageSize: 100 }),
      ]);
      if (!products.isSuccess || !products.data || !categoryResult.isSuccess || !categoryResult.data) {
        throw new Error('Không thể tải danh sách món ăn hoặc danh mục.');
      }
      setItems(products.data.data);
      setCategories(categoryResult.data.data.filter((category) =>
        workspace === 'admin' || !category.restaurantId || category.restaurantId === currentRestaurantId
      ));
    } catch (loadError) {
      setError(loadError instanceof Error ? loadError.message : 'Không thể tải danh sách sản phẩm.');
    } finally {
      setLoading(false);
    }
  }, [categoryId, search, workspace]);

  useEffect(() => {
    void load();
  }, [load]);

  useRealtimeRefresh(['catalog', 'restaurant'], () => {
    void load();
  });

  // Mở modal thêm mới hoặc sửa
  async function openForm(product?: ProductResponseDto) {
    if (product) {
      try {
        const detailRes = await productService.getDetailById(product.id);
        const costPriceRes = await productService.getCostPrice(product.id);
        if (!detailRes.isSuccess || !detailRes.data || !costPriceRes.isSuccess) {
          throw new Error(detailRes.message ?? 'Không thể tải chi tiết sản phẩm.');
        }
        const detail = detailRes.data;
        const images = detail?.images ?? [];
        const previews = images.map((img) => getImageUrl(img.imageUrl));
        setEditing(product);
        setForm({
          restaurantId: workspace === 'restaurant' ? restaurantId : product.restaurantId || '',
          categoryId: product.categoryId || '',
          name: product.name || '',
          description: detail?.description ?? product.description ?? '',
          price: String(product.price || 0),
          costPrice: costPriceRes.data === null ? '' : String(costPriceRes.data),
          isAvailable: product.isAvailable ?? true,
          isFeatured: product.isFeatured ?? false,
          displayOrder: String(product.displayOrder || 0),
          imageFiles: [],
          previews,
          mainImageIndex: images.findIndex((img) => img.isMain) >= 0 ? images.findIndex((img) => img.isMain) : 0,
        });
        setShowForm(true);
        return;
      } catch (detailError) {
        setError(detailError instanceof Error
          ? `${detailError.message} Biểu mẫu sẽ dùng thông tin cơ bản của món.`
          : 'Không thể tải chi tiết sản phẩm. Biểu mẫu sẽ dùng thông tin cơ bản của món.');
      }
    }

    setEditing(product || null);
    setForm(
      product
        ? {
            restaurantId: workspace === 'restaurant' ? restaurantId : product.restaurantId || '',
            categoryId: product.categoryId || '',
            name: product.name || '',
            description: product.description || '',
            price: String(product.price || 0),
            costPrice: '',
            isAvailable: product.isAvailable ?? true,
            isFeatured: product.isFeatured ?? false,
            displayOrder: String(product.displayOrder || 0),
            imageFiles: [],
            previews: product.mainImageUrl ? [getImageUrl(product.mainImageUrl)] : [],
            mainImageIndex: 0,
          }
        : { ...emptyForm, restaurantId: workspace === 'restaurant' ? restaurantId : '' }
    );
    setShowForm(true);
  }

  function handleImageFilesChange(fileList: FileList | null) {
    if (!fileList || fileList.length === 0) {
      setForm((prev) => ({ ...prev, imageFiles: [], previews: [], mainImageIndex: 0 }));
      return;
    }

    const newFiles = Array.from(fileList);
    const newPreviews = newFiles.map((file) => URL.createObjectURL(file));

    setForm((prev) => {
      const mergedFiles = [...(prev.imageFiles ?? []), ...newFiles];
      const mergedPreviews = [...(prev.previews ?? []), ...newPreviews];

      return {
        ...prev,
        imageFiles: mergedFiles,
        previews: mergedPreviews,
        mainImageIndex:
          prev.mainImageIndex >= mergedFiles.length ? 0 : Math.min(prev.mainImageIndex, mergedFiles.length - 1),
      };
    });
  }

  // Submit Form
  async function submit(event: FormEvent) {
    event.preventDefault();
    const price = Number(form.price);
    const costPrice = Number(form.costPrice);
    const displayOrder = Number(form.displayOrder);
    if (form.name.trim().length < 2) {
      setError('Tên món phải có ít nhất 2 ký tự.');
      return;
    }
    if (!form.categoryId) {
      setError('Vui lòng chọn danh mục cho món ăn.');
      return;
    }
    if (!Number.isFinite(price) || price <= 0) {
      setError('Giá món ăn phải lớn hơn 0.');
      return;
    }
    if (!form.costPrice.trim() || !Number.isFinite(costPrice) || costPrice < 0) {
      setError('Vui lòng nhập giá vốn hợp lệ để theo dõi lợi nhuận.');
      return;
    }
    if (!Number.isInteger(displayOrder) || displayOrder < 0) {
      setError('Thứ tự hiển thị phải là số nguyên không âm.');
      return;
    }
    setSubmitting(true);
    setError('');
    try {
      if (workspace === 'restaurant' && !restaurantId) {
        throw new Error('Không tìm thấy nhà hàng để gắn sản phẩm.');
      }
      const formData = new FormData();
      formData.append('restaurantId', workspace === 'restaurant' ? restaurantId : form.restaurantId);
      formData.append('categoryId', form.categoryId);
      formData.append('name', form.name.trim());
      formData.append('description', form.description.trim());
      formData.append('price', String(price));
      formData.append('costPrice', String(costPrice));
      formData.append('isAvailable', String(form.isAvailable));
      formData.append('isFeatured', String(form.isFeatured));
      formData.append('displayOrder', String(displayOrder));

      if (form.imageFiles.length > 0) {
        form.imageFiles.forEach((file) => {
          formData.append('imageFiles', file);
        });
        formData.append('mainImageIndex', String(form.mainImageIndex));
      }

      if (editing) {
        await productService.update(editing.id, formData);
        appToast.success(`Đã cập nhật món "${form.name.trim()}".`);
      } else {
        await productService.create(formData);
        appToast.success(`Đã thêm món "${form.name.trim()}".`);
      }
      setShowForm(false);
      invalidateTopics(['catalog', 'restaurant', 'admin']);
      await load();
    } catch (submitError) {
      const message = getApiErrorMessage(submitError, 'Không thể lưu thông tin sản phẩm.');
      setError(message);
      appToast.error(message);
    } finally {
      setSubmitting(false);
    }
  }

  // Đổi trạng thái ẩn/hiện sản phẩm
  async function toggle(product: ProductResponseDto) {
    try {
      await productService.toggle(product.id);
      appToast.info(
        product.isAvailable
          ? `Đã tạm ẩn món "${product.name}".`
          : `Đã mở bán lại món "${product.name}".`
      );
      invalidateTopics(['catalog', 'restaurant', 'admin']);
      await load();
    } catch (toggleError) {
      const message = getApiErrorMessage(toggleError, 'Không thể đổi trạng thái sản phẩm.');
      setError(message);
      appToast.error(message);
    }
  }

  // Xóa sản phẩm
  async function confirmRemove(product: ProductResponseDto) {
    setSubmitting(true);
    try {
      await productService.remove(product.id);
      setDeletingProduct(null);
      appToast.success(`Đã xóa món "${product.name}".`);
      invalidateTopics(['catalog', 'restaurant', 'admin']);
      await load();
    } catch (removeError) {
      const message = getApiErrorMessage(removeError, 'Không thể xóa sản phẩm.');
      setError(message);
      appToast.error(message);
    } finally {
      setSubmitting(false);
    }
  }

  async function downloadImportTemplate() {
    try {
      const { data } = await productService.downloadImportTemplate();
      const url = URL.createObjectURL(data);
      const link = document.createElement('a');
      link.href = url;
      link.download = 'food-delivery-products-template.xlsx';
      link.click();
      URL.revokeObjectURL(url);
    } catch (downloadError) {
      setImportError(getErrorMessage(downloadError, 'Không thể tải file mẫu.'));
    }
  }

  async function importProducts(event: FormEvent) {
    event.preventDefault();
    if (!importFile) {
      setImportError('Vui lòng chọn file Excel định dạng .xlsx.');
      return;
    }
    if (workspace === 'admin' && !importRestaurantId.trim()) {
      setImportError('Vui lòng nhập mã nhà hàng cần nhập thực đơn.');
      return;
    }

    setSubmitting(true);
    setImportError('');
    setNotice('');
    try {
      const payload = new FormData();
      payload.append('file', importFile);
      if (workspace === 'admin') {
        payload.append('restaurantId', importRestaurantId.trim());
      }

      const response = await productService.bulkImport(payload);
      if (!response.data.isSuccess || !response.data.data) {
        throw new Error(response.data.message ?? 'Không thể nhập thực đơn.');
      }

      const importSummary =
        `Đã nhập ${response.data.data.importedCount} món ăn` +
        (response.data.data.createdCategoryCount > 0
          ? ` và tạo ${response.data.data.createdCategoryCount} danh mục mới.`
          : '.');
      setNotice(importSummary);
      appToast.success(importSummary);
      setImportFile(null);
      setImportRestaurantId('');
      setShowImport(false);
      invalidateTopics(['catalog', 'restaurant', 'admin']);
      await load();
    } catch (importError) {
      const message = getApiErrorMessage(importError, 'Không thể nhập thực đơn từ file Excel.');
      setImportError(message);
      appToast.error(message);
    } finally {
      setSubmitting(false);
    }
  }

  const Layout = workspace === 'restaurant' ? RestaurantLayout : AdminLayout;
  const isRestaurant = workspace === 'restaurant';

  return (
    <Layout>
      <PageHeader
        eyebrow={isRestaurant ? 'Cửa hàng & Thực đơn' : 'Thực đơn hệ thống'}
        accent={isRestaurant ? 'sky' : 'orange'}
        title={isRestaurant ? 'Thực đơn nhà hàng' : 'Quản lý Sản phẩm'}
        description={
          isRestaurant
            ? `Quản lý món ăn${restaurantName ? ` của ${restaurantName}` : ''}, giá bán, giá vốn và trạng thái hiển thị.`
            : 'Quản lý toàn bộ món ăn, giá bán, danh mục và trạng thái mở bán trên hệ thống.'
        }
        action={
          <>
            <button
              type="button"
              onClick={() => void load()}
              disabled={loading}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-bold text-slate-700 shadow-sm transition hover:bg-slate-50 disabled:opacity-50"
            >
              <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
              Tải lại
            </button>
            <button
              type="button"
              onClick={() => {
                setError('');
                setImportError('');
                setImportFile(null);
                setImportRestaurantId('');
                setShowImport(true);
              }}
              disabled={isRestaurant && !restaurantId}
              className={`inline-flex items-center gap-2 rounded-xl border px-3.5 py-2 text-xs font-bold shadow-xs transition disabled:opacity-50 ${
                isRestaurant
                  ? 'border-sky-300 bg-sky-50/50 text-sky-700 hover:bg-sky-100/70'
                  : 'border-orange-300 bg-orange-50/50 text-orange-700 hover:bg-orange-100/70'
              }`}
            >
              <Upload size={15} />
              Nhập Excel
            </button>
            <button
              type="button"
              onClick={() => openForm()}
              disabled={isRestaurant && !restaurantId}
              className={`inline-flex items-center gap-2 rounded-xl px-4 py-2.5 text-xs font-bold text-white shadow-sm transition disabled:opacity-50 ${
                isRestaurant
                  ? 'bg-sky-600 shadow-sky-600/20 hover:bg-sky-700'
                  : 'bg-orange-500 shadow-orange-500/20 hover:bg-orange-600'
              }`}
            >
              <Plus size={16} />
              Thêm món ăn
            </button>
          </>
        }
      />

      {notice && (
        <div role="status" className="mb-4 rounded-2xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-700">
          {notice}
        </div>
      )}

      {error && (
        <div role="alert" className="mb-4 flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700">
          <span>{error}</span>
          <button type="button" onClick={() => void load()} disabled={loading} className="font-bold underline disabled:opacity-50">
            Thử tải lại
          </button>
        </div>
      )}

      <Panel>
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 bg-slate-50/50 p-4">
          <div className="flex flex-wrap items-center gap-3">
            <Input
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="Tìm tên món ăn..."
              leftIcon={<Search size={16} />}
              size="sm"
              containerClassName="w-full sm:w-64"
              fullWidth
            />
            <select
              value={categoryId}
              onChange={(e) => setCategoryId(e.target.value)}
              className="rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-semibold text-slate-700 shadow-xs outline-none focus:border-orange-500"
            >
              <option value="">Tất cả danh mục</option>
              {categories.map((category) => (
                <option key={category.id} value={category.id}>
                  {category.name}
                </option>
              ))}
            </select>
          </div>
          <span className="text-xs font-semibold text-slate-500">{items.length} sản phẩm</span>
        </div>

        {loading ? (
          <LoadingState message="Đang tải danh sách sản phẩm..." />
        ) : items.length === 0 ? (
          <EmptyState
            icon={PackageOpen}
            title="Chưa có món ăn nào"
            description="Bấm Thêm món ăn hoặc Nhập Excel để bắt đầu xây dựng thực đơn."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[850px] text-left text-sm">
              <thead>
                <tr className="border-b border-slate-100 bg-slate-50/60 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                  <th className="px-5 py-3.5">Ảnh</th>
                  <th className="px-5 py-3.5">Sản phẩm</th>
                  <th className="px-5 py-3.5">Danh mục</th>
                  <th className="px-5 py-3.5">Giá bán</th>
                  <th className="px-5 py-3.5">Trạng thái</th>
                  <th className="px-5 py-3.5 text-right">Thao tác</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {items.map((product) => (
                  <tr key={product.id} className="transition-colors hover:bg-slate-50/70">
                    <td className="px-5 py-3.5">
                      <div className="flex h-12 w-12 items-center justify-center overflow-hidden rounded-xl border border-slate-200 bg-slate-50">
                        {product.mainImageUrl ? (
                          <img
                            src={getImageUrl(product.mainImageUrl)}
                            alt={product.name}
                            className="h-full w-full object-cover"
                          />
                        ) : (
                          <ChartBarStacked size={18} className="text-slate-400" />
                        )}
                      </div>
                    </td>
                    <td className="px-5 py-3.5">
                      <p className="font-semibold text-slate-900">{product.name}</p>
                      <p className="mt-0.5 text-xs text-slate-500">
                        {product.isFeatured ? (
                          <span className="font-semibold text-amber-600">★ Sản phẩm nổi bật</span>
                        ) : (
                          'Sản phẩm thường'
                        )}
                      </p>
                    </td>
                    <td className="px-5 py-3.5">
                      <span className="inline-flex rounded-lg bg-slate-100 px-2.5 py-1 text-xs font-medium text-slate-700">
                        {product.categoryName || 'N/A'}
                      </span>
                    </td>
                    <td className="px-5 py-3.5 font-bold tabular-nums text-slate-900">
                      {money.format(product.price)}
                    </td>
                    <td className="px-5 py-3.5">
                      <button
                        type="button"
                        onClick={() => void toggle(product)}
                        className={`rounded-full px-3 py-1 text-xs font-semibold transition ${
                          product.isAvailable
                            ? 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200/70 hover:bg-emerald-100'
                            : 'bg-slate-100 text-slate-500 hover:bg-slate-200'
                        }`}
                      >
                        {product.isAvailable ? 'Đang bán' : 'Tạm ẩn'}
                      </button>
                    </td>
                    <td className="px-5 py-3.5 text-right">
                      <div className="inline-flex items-center gap-1.5">
                        <button
                          type="button"
                          onClick={() => openForm(product)}
                          title="Sửa"
                          className="rounded-xl border border-slate-200 bg-white p-2 text-slate-600 transition hover:border-orange-300 hover:bg-orange-50 hover:text-orange-600"
                        >
                          <Pencil size={15} />
                        </button>
                        <button
                          type="button"
                          onClick={() => setDeletingProduct(product)}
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

      <ConfirmationModal
        open={Boolean(deletingProduct)}
        title="Xóa sản phẩm?"
        description={
          deletingProduct ? `Bạn có chắc chắn muốn xóa món "${deletingProduct.name}" khỏi thực đơn?` : ''
        }
        confirmLabel="Xóa sản phẩm"
        tone="danger"
        isLoading={submitting}
        onCancel={() => setDeletingProduct(null)}
        onConfirm={() => {
          if (deletingProduct) return confirmRemove(deletingProduct);
        }}
      />

      {/* Modal Thêm/Sửa */}
      <AdminModal
        open={showForm}
        onClose={() => setShowForm(false)}
        title={editing ? 'Sửa sản phẩm' : 'Thêm sản phẩm'}
        description="Thông tin món ăn và trạng thái hiển thị."
      >
        <form onSubmit={submit}>
          {workspace === 'admin' && !editing && (
            <Field
              label="Restaurant ID"
              value={form.restaurantId}
              onChange={(restaurantId) => setForm({ ...form, restaurantId })}
              required
            />
          )}

          <Field
            label="Tên sản phẩm"
            value={form.name}
            onChange={(name) => setForm({ ...form, name })}
            required
          />

          <label className="mb-4 block text-sm font-semibold text-slate-700">
            Danh mục
            <select
              required
              value={form.categoryId}
              onChange={(e) => setForm({ ...form, categoryId: e.target.value })}
              className="mt-1 w-full rounded-lg border border-slate-200 bg-white px-3 py-2 font-normal outline-none focus:border-orange-500"
            >
              <option value="">Chọn danh mục</option>
              {categories.map((category) => (
                <option key={category.id} value={category.id}>
                  {category.name}
                </option>
              ))}
            </select>
          </label>

          <Field
            label="Giá"
            type="number"
            value={form.price}
            onChange={(price) => setForm({ ...form, price })}
            required
          />

          <Field
            label="Giá vốn (để tính lợi nhuận)"
            type="number"
            value={form.costPrice}
            onChange={(costPrice) => setForm({ ...form, costPrice })}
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
            value={form.displayOrder}
            onChange={(displayOrder) => setForm({ ...form, displayOrder })}
          />

          <div className="mt-4">
            <label className="mb-2 block text-sm font-semibold text-slate-700">
              Ảnh sản phẩm
            </label>

            <div className="rounded-xl border border-dashed border-slate-300 bg-slate-50 p-3">
              <input
                type="file"
                accept="image/*"
                multiple
                onChange={(e) => handleImageFilesChange(e.target.files)}
                className="block w-full text-sm text-slate-600 file:mr-4 file:rounded-lg file:border-0 file:bg-orange-500 file:px-4 file:py-2 file:text-sm file:font-semibold file:text-white hover:file:bg-orange-600"
              />

              {form.previews.length > 0 && (
                <div className="mt-3 flex flex-wrap gap-3">
                  {form.previews.map((preview, index) => (
                    <label
                      key={`${preview}-${index}`}
                      className="flex cursor-pointer flex-col items-center gap-1 text-xs"
                    >
                      <div className="relative h-16 w-16 overflow-hidden rounded-lg border border-slate-200 bg-white">
                        <img src={preview} alt={`preview-${index}`} className="h-full w-full object-cover" />
                        {index === form.mainImageIndex && (
                          <span className="absolute bottom-1 left-1 rounded bg-orange-500 px-1.5 py-0.5 text-[10px] font-bold text-white">
                            Main
                          </span>
                        )}
                      </div>
                      <input
                        type="radio"
                        name="mainImage"
                        checked={index === form.mainImageIndex}
                        onChange={() => setForm((prev) => ({ ...prev, mainImageIndex: index }))}
                        className="h-4 w-4 accent-orange-500"
                      />
                    </label>
                  ))}
                </div>
              )}
            </div>
          </div>

          <label className="mb-3 mt-4 flex items-center gap-2 text-sm font-semibold text-slate-700">
            <input
              type="checkbox"
              checked={form.isAvailable}
              onChange={(e) => setForm({ ...form, isAvailable: e.target.checked })}
              className="rounded border-slate-300 text-orange-500 focus:ring-orange-500"
            />
            Đang bán
          </label>

          <label className="flex items-center gap-2 text-sm font-semibold text-slate-700">
            <input
              type="checkbox"
              checked={form.isFeatured}
              onChange={(e) => setForm({ ...form, isFeatured: e.target.checked })}
              className="rounded border-slate-300 text-orange-500 focus:ring-orange-500"
            />
            Sản phẩm nổi bật
          </label>

          <div className="mt-6 flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setShowForm(false)}
              className="rounded-lg border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-slate-50"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting}
              className="rounded-lg bg-orange-500 px-4 py-2 text-sm font-bold text-white transition hover:bg-orange-600 disabled:opacity-50"
            >
              {submitting ? 'Đang lưu...' : 'Lưu'}
            </button>
          </div>
        </form>
      </AdminModal>

      <AdminModal
        open={showImport}
        onClose={() => setShowImport(false)}
        title="Nhập thực đơn từ Excel"
        description="Tải mẫu, điền thông tin món ăn rồi chọn file .xlsx để nhập."
      >
        <form onSubmit={importProducts}>
          {workspace === 'admin' && (
            <Field
              label="Restaurant ID"
              value={importRestaurantId}
              onChange={setImportRestaurantId}
              required
            />
          )}

          <button
            type="button"
            onClick={() => void downloadImportTemplate()}
            className="mb-4 flex items-center gap-2 rounded-lg border border-slate-200 px-3 py-2 text-sm font-semibold text-slate-700 hover:bg-slate-50"
          >
            <Download size={16} />
            Tải file Excel mẫu
          </button>

          <label className="mb-2 block text-sm font-semibold text-slate-700">
            File thực đơn (.xlsx)
            <input
              type="file"
              accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
              required
              onChange={(event) => setImportFile(event.target.files?.[0] ?? null)}
              className="mt-1 block w-full rounded-lg border border-slate-200 px-3 py-2 text-sm font-normal file:mr-3 file:rounded-md file:border-0 file:bg-orange-500 file:px-3 file:py-1.5 file:font-semibold file:text-white"
            />
          </label>
          <p className="mb-5 text-xs text-muted">
            Tên món, giá bán, giá vốn và danh mục là bắt buộc. Danh mục chưa tồn tại sẽ được tạo tự động; ảnh có thể thêm sau.
          </p>
          {importError && (
            <div role="alert" className="mb-4 whitespace-pre-line rounded-lg border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
              {importError}
            </div>
          )}

          <div className="flex justify-end gap-2">
            <button
              type="button"
              onClick={() => setShowImport(false)}
              className="rounded-lg border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-slate-50"
            >
              Hủy
            </button>
            <button
              type="submit"
              disabled={submitting || !importFile}
              className="rounded-lg bg-orange-500 px-4 py-2 text-sm font-bold text-white transition hover:bg-orange-600 disabled:opacity-50"
            >
              {submitting ? 'Đang nhập...' : 'Nhập thực đơn'}
            </button>
          </div>
        </form>
      </AdminModal>
    </Layout>
  );
}

/* Component Field tái sử dụng */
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