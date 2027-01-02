import { useCallback, useEffect, useState } from 'react';
import {
  Check,
  Edit3,
  Link2,
  Loader2,
  Plus,
  RefreshCw,
  SlidersHorizontal,
  ToggleLeft,
  ToggleRight,
  Trash2,
  X,
} from 'lucide-react';
import { RestaurantLayout } from './RestaurantLayout';
import { LoadingState, PageHeader, Panel } from '@/components/admin/AdminUI';
import { modifierService } from '@/services/modifier.service';
import { productService } from '@/services/product.service';
import { restaurantService } from '@/services/restaurant.service';
import { invalidateTopics, useRealtimeRefresh } from '@/services/realtimeSync';
import type {
  ModifierGroupDto,
  ModifierSelectionType,
  ProductResponseDto,
  SaveModifierGroupRequest,
  UpsertModifierOptionRequest,
} from '@/types';
import { appToast, getApiErrorMessage } from '@/utils/toast';

function formatVnd(value: number): string {
  return `${Math.round(value).toLocaleString('vi-VN')}đ`;
}

function emptyOption(order: number): UpsertModifierOptionRequest {
  return {
    name: '',
    priceDelta: 0,
    costDelta: null,
    isAvailable: true,
    displayOrder: order,
  };
}

export default function RestaurantModifiersPage() {
  const [groups, setGroups] = useState<ModifierGroupDto[]>([]);
  const [products, setProducts] = useState<ProductResponseDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);

  // Create / Edit modal state
  const [modalOpen, setModalOpen] = useState(false);
  const [editingGroupId, setEditingGroupId] = useState<string | null>(null);
  const [formName, setFormName] = useState('');
  const [formDescription, setFormDescription] = useState('');
  const [formSelectionType, setFormSelectionType] = useState<ModifierSelectionType>(0);
  const [formIsRequired, setFormIsRequired] = useState(false);
  const [formMinSelect, setFormMinSelect] = useState(0);
  const [formMaxSelect, setFormMaxSelect] = useState(1);
  const [formIsActive, setFormIsActive] = useState(true);
  const [formOptions, setFormOptions] = useState<UpsertModifierOptionRequest[]>([emptyOption(0)]);

  // Assign products modal state
  const [assignGroup, setAssignGroup] = useState<ModifierGroupDto | null>(null);
  const [selectedProductIds, setSelectedProductIds] = useState<Set<string>>(new Set());
  const [assigning, setAssigning] = useState(false);

  const loadData = useCallback(async () => {
    setLoading(true);
    try {
      const [groupsRes, profileRes] = await Promise.all([
        modifierService.getRestaurantGroups(),
        restaurantService.getProfile(),
      ]);
      if (groupsRes.isSuccess && groupsRes.data) {
        setGroups(groupsRes.data);
      }
      const restId = profileRes.data?.id;
      if (restId) {
        const productsRes = await productService.getAll({
          restaurantId: restId,
          page: 1,
          pageSize: 100,
        });
        if (productsRes.isSuccess && productsRes.data?.data) {
          setProducts(productsRes.data.data);
        }
      }
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể tải danh sách nhóm tùy chọn.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadData();
  }, [loadData]);

  useRealtimeRefresh(['catalog', 'restaurant'], () => {
    void loadData();
  });

  const openCreateModal = () => {
    setEditingGroupId(null);
    setFormName('');
    setFormDescription('');
    setFormSelectionType(0);
    setFormIsRequired(true);
    setFormMinSelect(1);
    setFormMaxSelect(1);
    setFormIsActive(true);
    setFormOptions([
      { name: 'Size M', priceDelta: 0, costDelta: 0, isAvailable: true, displayOrder: 0 },
      { name: 'Size L', priceDelta: 10000, costDelta: 4000, isAvailable: true, displayOrder: 1 },
    ]);
    setModalOpen(true);
  };

  const openEditModal = (group: ModifierGroupDto) => {
    setEditingGroupId(group.id);
    setFormName(group.name);
    setFormDescription(group.description ?? '');
    setFormSelectionType(group.selectionType);
    setFormIsRequired(group.isRequired);
    setFormMinSelect(group.minSelect);
    setFormMaxSelect(group.maxSelect);
    setFormIsActive(group.isActive);
    setFormOptions(
      group.options.length > 0
        ? group.options.map((o, idx) => ({
            id: o.id,
            name: o.name,
            priceDelta: o.priceDelta,
            costDelta: o.costDelta ?? null,
            isAvailable: o.isAvailable,
            displayOrder: o.displayOrder || idx,
          }))
        : [emptyOption(0)],
    );
    setModalOpen(true);
  };

  const handleSaveGroup = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!formName.trim()) {
      appToast.warning('Vui lòng nhập tên nhóm tùy chọn.');
      return;
    }
    const cleanOptions = formOptions
      .map((o, idx) => ({ ...o, name: o.name.trim(), displayOrder: idx }))
      .filter((o) => o.name.length > 0);
    if (cleanOptions.length === 0) {
      appToast.warning('Vui lòng thêm ít nhất 1 lựa chọn.');
      return;
    }

    const payload: SaveModifierGroupRequest = {
      name: formName.trim(),
      description: formDescription.trim() || null,
      selectionType: formSelectionType,
      isRequired: formIsRequired,
      minSelect: formSelectionType === 0 ? (formIsRequired ? 1 : 0) : formMinSelect,
      maxSelect: formSelectionType === 0 ? 1 : Math.max(1, formMaxSelect),
      displayOrder: editingGroupId
        ? groups.find((g) => g.id === editingGroupId)?.displayOrder ?? 0
        : groups.length,
      isActive: formIsActive,
      options: cleanOptions,
    };

    setSaving(true);
    try {
      const res = editingGroupId
        ? await modifierService.updateGroup(editingGroupId, payload)
        : await modifierService.createGroup(payload);

      if (!res.isSuccess) {
        appToast.error(res.message ?? 'Không thể lưu nhóm tùy chọn.');
        return;
      }

      appToast.success(editingGroupId ? 'Đã cập nhật nhóm tùy chọn.' : 'Đã tạo nhóm tùy chọn mới.');
      setModalOpen(false);
      invalidateTopics(['catalog', 'restaurant']);
      await loadData();
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể lưu nhóm tùy chọn.'));
    } finally {
      setSaving(false);
    }
  };

  const handleDeleteGroup = async (group: ModifierGroupDto) => {
    if (!window.confirm(`Xóa nhóm tùy chọn "${group.name}"? Các món đang gắn sẽ bỏ liên kết nhóm này.`)) {
      return;
    }
    try {
      const res = await modifierService.deleteGroup(group.id);
      if (!res.isSuccess) {
        appToast.error(res.message ?? 'Không thể xóa nhóm tùy chọn.');
        return;
      }
      appToast.success(`Đã xóa nhóm "${group.name}".`);
      invalidateTopics(['catalog', 'restaurant']);
      await loadData();
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể xóa nhóm tùy chọn.'));
    }
  };

  const handleToggleOption = async (optionId: string) => {
    try {
      const res = await modifierService.toggleOption(optionId);
      if (!res.isSuccess || !res.data) {
        appToast.error(res.message ?? 'Không thể đổi trạng thái tùy chọn.');
        return;
      }
      const updated = res.data;
      setGroups((prev) =>
        prev.map((g) => ({
          ...g,
          options: g.options.map((o) => (o.id === updated.id ? { ...o, isAvailable: updated.isAvailable } : o)),
        })),
      );
      appToast.success(
        updated.isAvailable ? `Đã bật lại "${updated.name}".` : `Đã tạm tắt "${updated.name}".`,
      );
      invalidateTopics(['catalog', 'restaurant']);
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể đổi trạng thái tùy chọn.'));
    }
  };

  const openAssignModal = (group: ModifierGroupDto) => {
    setAssignGroup(group);
    setSelectedProductIds(new Set(group.assignedProductIds ?? []));
  };

  const handleSaveAssignment = async () => {
    if (!assignGroup) return;
    setAssigning(true);
    try {
      const res = await modifierService.assignProducts(assignGroup.id, Array.from(selectedProductIds));
      if (!res.isSuccess) {
        appToast.error(res.message ?? 'Không thể gán món ăn.');
        return;
      }
      appToast.success(`Đã gắn "${assignGroup.name}" cho ${selectedProductIds.size} món.`);
      setAssignGroup(null);
      invalidateTopics(['catalog', 'restaurant']);
      await loadData();
    } catch (err) {
      appToast.error(getApiErrorMessage(err, 'Không thể cập nhật gán món ăn.'));
    } finally {
      setAssigning(false);
    }
  };

  return (
    <RestaurantLayout>
      <PageHeader
        eyebrow="Nhà hàng / Thực đơn mở rộng"
        title="Nhóm Tùy chọn & Topping"
        description="Tạo các nhóm dùng chung (Size M/L, Mức đường/đá, Thêm topping cộng giá) và gắn hàng loạt vào các món ăn của quán."
        action={
          <>
            <button
              type="button"
              onClick={() => void loadData()}
              className="inline-flex items-center gap-2 rounded-xl border border-slate-200 bg-white px-3.5 py-2.5 text-sm font-semibold text-slate-700 hover:bg-slate-50"
            >
              <RefreshCw size={15} className={loading ? 'animate-spin' : ''} />
              Làm mới
            </button>
            <button
              type="button"
              onClick={openCreateModal}
              className="inline-flex items-center gap-2 rounded-xl bg-gradient-to-r from-[#E8441A] to-[#FF6B35] px-4 py-2.5 text-sm font-bold text-white shadow-sm hover:brightness-105"
            >
              <Plus size={16} />
              Tạo nhóm tùy chọn
            </button>
          </>
        }
      />

      {loading ? (
        <LoadingState message="Đang tải danh sách nhóm tùy chọn & topping..." />
      ) : groups.length === 0 ? (
        <Panel title="Chưa có nhóm tùy chọn nào" subtitle="Tạo nhóm Size, Mức đường, hoặc Topping để tăng doanh thu trên mỗi món">
          <div className="flex flex-col items-center justify-center p-10 text-center">
            <SlidersHorizontal size={36} className="text-slate-300" />
            <p className="mt-3 text-sm font-medium text-slate-600">
              Bạn chưa tạo nhóm tùy chọn nào cho thực đơn quán.
            </p>
            <button
              type="button"
              onClick={openCreateModal}
              className="mt-4 inline-flex items-center gap-2 rounded-xl bg-[#E8441A] px-4 py-2 text-sm font-bold text-white hover:bg-[#CC3A15]"
            >
              <Plus size={15} />
              Tạo nhóm đầu tiên
            </button>
          </div>
        </Panel>
      ) : (
        <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
          {groups.map((group) => (
            <Panel
              key={group.id}
              title={group.name}
              subtitle={group.description || undefined}
              action={
                <div className="flex items-center gap-1.5">
                  <button
                    type="button"
                    onClick={() => openAssignModal(group)}
                    className="inline-flex items-center gap-1 rounded-lg border border-orange-200 bg-orange-50 px-2.5 py-1.5 text-xs font-semibold text-[#E8441A] hover:bg-orange-100"
                  >
                    <Link2 size={13} />
                    Gắn món ({group.assignedProductIds?.length ?? 0})
                  </button>
                  <button
                    type="button"
                    onClick={() => openEditModal(group)}
                    className="rounded-lg border border-slate-200 p-1.5 text-slate-600 hover:bg-slate-100"
                    title="Chỉnh sửa"
                  >
                    <Edit3 size={14} />
                  </button>
                  <button
                    type="button"
                    onClick={() => void handleDeleteGroup(group)}
                    className="rounded-lg border border-slate-200 p-1.5 text-red-500 hover:bg-red-50"
                    title="Xóa nhóm"
                  >
                    <Trash2 size={14} />
                  </button>
                </div>
              }
            >
              <div className="space-y-3 p-5">
                <div className="flex flex-wrap gap-1.5 text-[11px] font-semibold">
                  <span className="rounded-full bg-slate-100 px-2.5 py-0.5 text-slate-700">
                    {group.selectionType === 0 ? 'Chọn 1 (Single)' : `Chọn nhiều (${group.minSelect}–${group.maxSelect})`}
                  </span>
                  <span
                    className={`rounded-full px-2.5 py-0.5 ${
                      group.isRequired
                        ? 'bg-orange-100 text-orange-800'
                        : 'bg-sky-50 text-sky-700'
                    }`}
                  >
                    {group.isRequired ? 'Bắt buộc chọn' : 'Không bắt buộc'}
                  </span>
                  {!group.isActive && (
                    <span className="rounded-full bg-red-100 px-2.5 py-0.5 text-red-700">
                      Đang ẩn
                    </span>
                  )}
                </div>

                <div className="divide-y divide-slate-100 rounded-xl border border-slate-100">
                  {group.options.map((opt) => (
                    <div
                      key={opt.id}
                      className="flex items-center justify-between gap-3 px-3.5 py-2.5 text-sm"
                    >
                      <div className="min-w-0">
                        <p className={`font-semibold ${opt.isAvailable ? 'text-slate-900' : 'text-slate-400 line-through'}`}>
                          {opt.name}
                        </p>
                        <p className="text-xs text-slate-500">
                          Cộng giá: <strong className="text-[#E8441A]">+{formatVnd(opt.priceDelta)}</strong>
                          {typeof opt.costDelta === 'number' && opt.costDelta > 0 && (
                            <span className="ml-2 text-slate-400">
                              (Giá vốn: +{formatVnd(opt.costDelta)})
                            </span>
                          )}
                        </p>
                      </div>
                      <button
                        type="button"
                        onClick={() => void handleToggleOption(opt.id)}
                        className={`inline-flex items-center gap-1 rounded-lg px-2.5 py-1 text-xs font-semibold transition ${
                          opt.isAvailable
                            ? 'bg-emerald-50 text-emerald-700 hover:bg-emerald-100'
                            : 'bg-slate-100 text-slate-500 hover:bg-slate-200'
                        }`}
                      >
                        {opt.isAvailable ? <ToggleRight size={16} /> : <ToggleLeft size={16} />}
                        {opt.isAvailable ? 'Còn' : 'Hết'}
                      </button>
                    </div>
                  ))}
                </div>
              </div>
            </Panel>
          ))}
        </div>
      )}

      {/* Modal Create / Edit Group */}
      {modalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4 backdrop-blur-xs">
          <form
            onSubmit={handleSaveGroup}
            className="flex max-h-[90vh] w-full max-w-xl flex-col overflow-hidden rounded-2xl bg-white shadow-2xl"
          >
            <div className="flex items-center justify-between border-b border-slate-100 px-5 py-4">
              <h3 className="font-display text-base font-bold text-slate-900">
                {editingGroupId ? 'Chỉnh sửa nhóm tùy chọn' : 'Tạo nhóm tùy chọn mới'}
              </h3>
              <button
                type="button"
                onClick={() => setModalOpen(false)}
                className="rounded-lg p-1.5 text-slate-400 hover:bg-slate-100"
              >
                <X size={18} />
              </button>
            </div>

            <div className="space-y-4 overflow-y-auto p-5 text-sm">
              <div>
                <label className="mb-1 block font-semibold text-slate-700">Tên nhóm *</label>
                <input
                  type="text"
                  required
                  value={formName}
                  onChange={(e) => setFormName(e.target.value)}
                  placeholder="VD: Chọn Size, Mức đường, Thêm Topping..."
                  className="w-full rounded-xl border border-slate-200 px-3.5 py-2 focus:border-[#E8441A] focus:outline-none"
                />
              </div>

              <div>
                <label className="mb-1 block font-semibold text-slate-700">Mô tả ngắn</label>
                <input
                  type="text"
                  value={formDescription}
                  onChange={(e) => setFormDescription(e.target.value)}
                  placeholder="VD: Chọn tối đa 3 topping"
                  className="w-full rounded-xl border border-slate-200 px-3.5 py-2 focus:border-[#E8441A] focus:outline-none"
                />
              </div>

              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="mb-1 block font-semibold text-slate-700">Kiểu chọn</label>
                  <select
                    value={formSelectionType}
                    onChange={(e) => {
                      const next = Number(e.target.value) as ModifierSelectionType;
                      setFormSelectionType(next);
                      if (next === 0) setFormMaxSelect(1);
                      else if (formMaxSelect < 2) setFormMaxSelect(3);
                    }}
                    className="w-full rounded-xl border border-slate-200 px-3 py-2 focus:border-[#E8441A] focus:outline-none"
                  >
                    <option value={0}>Chọn 1 (Radio)</option>
                    <option value={1}>Chọn nhiều (Checkbox)</option>
                  </select>
                </div>

                <div className="flex items-end gap-4 pb-2">
                  <label className="flex cursor-pointer items-center gap-2 font-semibold text-slate-700">
                    <input
                      type="checkbox"
                      checked={formIsRequired}
                      onChange={(e) => {
                        setFormIsRequired(e.target.checked);
                        if (e.target.checked && formMinSelect < 1) setFormMinSelect(1);
                      }}
                      className="h-4 w-4 accent-[#E8441A]"
                    />
                    Bắt buộc
                  </label>
                  <label className="flex cursor-pointer items-center gap-2 font-semibold text-slate-700">
                    <input
                      type="checkbox"
                      checked={formIsActive}
                      onChange={(e) => setFormIsActive(e.target.checked)}
                      className="h-4 w-4 accent-[#E8441A]"
                    />
                    Kích hoạt
                  </label>
                </div>
              </div>

              {formSelectionType === 1 && (
                <div className="grid grid-cols-2 gap-3">
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-600">Chọn tối thiểu</label>
                    <input
                      type="number"
                      min={0}
                      max={20}
                      value={formMinSelect}
                      onChange={(e) => setFormMinSelect(Math.max(0, Number(e.target.value)))}
                      className="w-full rounded-xl border border-slate-200 px-3 py-2"
                    />
                  </div>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-600">Chọn tối đa</label>
                    <input
                      type="number"
                      min={1}
                      max={20}
                      value={formMaxSelect}
                      onChange={(e) => setFormMaxSelect(Math.max(1, Number(e.target.value)))}
                      className="w-full rounded-xl border border-slate-200 px-3 py-2"
                    />
                  </div>
                </div>
              )}

              <div>
                <div className="mb-2 flex items-center justify-between">
                  <label className="font-semibold text-slate-700">Danh sách lựa chọn *</label>
                  <button
                    type="button"
                    onClick={() => setFormOptions((prev) => [...prev, emptyOption(prev.length)])}
                    className="inline-flex items-center gap-1 rounded-lg bg-orange-50 px-2.5 py-1 text-xs font-bold text-[#E8441A] hover:bg-orange-100"
                  >
                    <Plus size={13} /> Thêm lựa chọn
                  </button>
                </div>

                <div className="space-y-2">
                  {formOptions.map((opt, idx) => (
                    <div
                      key={idx}
                      className="grid grid-cols-[1fr_110px_100px_32px] items-center gap-2 rounded-xl border border-slate-200 bg-slate-50/70 p-2"
                    >
                      <input
                        type="text"
                        required
                        value={opt.name}
                        onChange={(e) =>
                          setFormOptions((prev) =>
                            prev.map((item, i) => (i === idx ? { ...item, name: e.target.value } : item)),
                          )
                        }
                        placeholder="Tên (vd: Trân châu trắng)"
                        className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs focus:border-[#E8441A] focus:outline-none"
                      />
                      <input
                        type="number"
                        min={0}
                        step={1000}
                        value={opt.priceDelta}
                        onChange={(e) =>
                          setFormOptions((prev) =>
                            prev.map((item, i) =>
                              i === idx ? { ...item, priceDelta: Math.max(0, Number(e.target.value)) } : item,
                            ),
                          )
                        }
                        placeholder="+Giá bán"
                        title="Giá cộng thêm (VND)"
                        className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs focus:border-[#E8441A] focus:outline-none"
                      />
                      <input
                        type="number"
                        min={0}
                        step={1000}
                        value={opt.costDelta ?? ''}
                        onChange={(e) =>
                          setFormOptions((prev) =>
                            prev.map((item, i) =>
                              i === idx
                                ? { ...item, costDelta: e.target.value === '' ? null : Math.max(0, Number(e.target.value)) }
                                : item,
                            ),
                          )
                        }
                        placeholder="+Giá vốn"
                        title="Giá vốn cộng thêm (tùy chọn)"
                        className="rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs focus:border-[#E8441A] focus:outline-none"
                      />
                      <button
                        type="button"
                        disabled={formOptions.length <= 1}
                        onClick={() => setFormOptions((prev) => prev.filter((_, i) => i !== idx))}
                        className="flex h-7 w-7 items-center justify-center rounded-lg text-red-500 hover:bg-red-50 disabled:opacity-30"
                      >
                        <Trash2 size={14} />
                      </button>
                    </div>
                  ))}
                </div>
              </div>
            </div>

            <div className="flex justify-end gap-2 border-t border-slate-100 px-5 py-3.5">
              <button
                type="button"
                onClick={() => setModalOpen(false)}
                className="rounded-xl border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-slate-50"
              >
                Hủy
              </button>
              <button
                type="submit"
                disabled={saving}
                className="inline-flex items-center gap-2 rounded-xl bg-[#E8441A] px-5 py-2 text-sm font-bold text-white hover:bg-[#CC3A15] disabled:opacity-50"
              >
                {saving && <Loader2 size={14} className="animate-spin" />}
                Lưu nhóm tùy chọn
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Modal Assign Products */}
      {assignGroup && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/50 p-4 backdrop-blur-xs">
          <div className="flex max-h-[85vh] w-full max-w-lg flex-col overflow-hidden rounded-2xl bg-white shadow-2xl">
            <div className="flex items-center justify-between border-b border-slate-100 px-5 py-4">
              <div>
                <h3 className="font-display text-base font-bold text-slate-900">
                  Gắn nhóm "{assignGroup.name}" vào thực đơn
                </h3>
                <p className="text-xs text-slate-500">
                  Đã chọn {selectedProductIds.size}/{products.length} món
                </p>
              </div>
              <button
                type="button"
                onClick={() => setAssignGroup(null)}
                className="rounded-lg p-1.5 text-slate-400 hover:bg-slate-100"
              >
                <X size={18} />
              </button>
            </div>

            <div className="border-b border-slate-100 px-5 py-2.5">
              <button
                type="button"
                onClick={() =>
                  setSelectedProductIds(
                    selectedProductIds.size === products.length
                      ? new Set()
                      : new Set(products.map((p) => p.id)),
                  )
                }
                className="text-xs font-bold text-[#E8441A] hover:underline"
              >
                {selectedProductIds.size === products.length ? 'Bỏ chọn tất cả' : 'Chọn tất cả món'}
              </button>
            </div>

            <div className="flex-1 divide-y divide-slate-100 overflow-y-auto px-5 py-2">
              {products.map((product) => {
                const checked = selectedProductIds.has(product.id);
                return (
                  <label
                    key={product.id}
                    className="flex cursor-pointer items-center justify-between gap-3 py-2.5 text-sm"
                  >
                    <div className="flex items-center gap-3">
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={() =>
                          setSelectedProductIds((prev) => {
                            const next = new Set(prev);
                            if (next.has(product.id)) next.delete(product.id);
                            else next.add(product.id);
                            return next;
                          })
                        }
                        className="h-4 w-4 accent-[#E8441A]"
                      />
                      <div>
                        <p className="font-semibold text-slate-900">{product.name}</p>
                        <p className="text-xs text-slate-500">
                          {product.categoryName} · {formatVnd(product.price)}
                        </p>
                      </div>
                    </div>
                    {checked && <Check size={15} className="text-emerald-600" />}
                  </label>
                );
              })}
            </div>

            <div className="flex justify-end gap-2 border-t border-slate-100 px-5 py-3.5">
              <button
                type="button"
                onClick={() => setAssignGroup(null)}
                className="rounded-xl border border-slate-200 px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-slate-50"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={assigning}
                onClick={handleSaveAssignment}
                className="inline-flex items-center gap-2 rounded-xl bg-[#E8441A] px-5 py-2 text-sm font-bold text-white hover:bg-[#CC3A15] disabled:opacity-50"
              >
                {assigning && <Loader2 size={14} className="animate-spin" />}
                Lưu liên kết ({selectedProductIds.size})
              </button>
            </div>
          </div>
        </div>
      )}
    </RestaurantLayout>
  );
}
