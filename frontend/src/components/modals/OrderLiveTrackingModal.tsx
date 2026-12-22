import { useCallback, useEffect, useMemo, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Bike, Clock3, MapPin, MessageCircle, Phone, Radio, RefreshCw, Store, X } from 'lucide-react';
import {
  CircleMarker,
  MapContainer,
  Polyline,
  TileLayer,
  Tooltip,
  useMap,
} from 'react-leaflet';
import 'leaflet/dist/leaflet.css';
import { OrderChatModal } from '@/components/modals/OrderChatModal';
import { tokenStore } from '@/services/api';
import {
  trackingService,
  type OrderLiveLocationEvent,
  type OrderTrackingSnapshot,
} from '@/services/tracking.service';
import { ORDER_CHAT_CHANNEL } from '@/types';

interface OrderLiveTrackingModalProps {
  isOpen: boolean;
  orderId: string;
  orderCode: string;
  onClose: () => void;
}

const STATUS_LABELS: Record<string, string> = {
  '1': 'Chờ xác nhận',
  '2': 'Chờ bạn phản hồi',
  '3': 'Đã xác nhận',
  '4': 'Đang chuẩn bị món',
  '5': 'Sẵn sàng lấy hàng',
  '6': 'Tài xế đang giao hàng',
  '7': 'Đã giao thành công',
  '8': 'Đã hủy',
  Pending: 'Chờ xác nhận',
  WaitingCustomerDecision: 'Chờ bạn phản hồi',
  Confirmed: 'Đã xác nhận',
  Preparing: 'Đang chuẩn bị món',
  ReadyForPickup: 'Sẵn sàng lấy hàng',
  Shipping: 'Tài xế đang giao hàng',
  Completed: 'Đã giao thành công',
  Cancelled: 'Đã hủy',
};

function getHubUrl() {
  const apiUrl = new URL((import.meta.env.VITE_API_URL || '/api').trim(), window.location.origin);
  const apiPath = apiUrl.pathname.replace(/\/api\/?$/, '');
  apiUrl.pathname = `${apiPath}/notificationHub`;
  apiUrl.search = '';
  apiUrl.hash = '';
  return apiUrl.toString();
}

function isValidCoord(lat?: number | null, lng?: number | null): boolean {
  return (
    typeof lat === 'number' &&
    typeof lng === 'number' &&
    Number.isFinite(lat) &&
    Number.isFinite(lng) &&
    (lat !== 0 || lng !== 0)
  );
}

function FitBoundsHelper({ points }: { points: [number, number][] }) {
  const map = useMap();
  useEffect(() => {
    if (points.length === 1) {
      map.setView(points[0], 14);
    } else if (points.length > 1) {
      map.fitBounds(points, { padding: [40, 40], maxZoom: 15 });
    }
  }, [map, points]);
  return null;
}

export function OrderLiveTrackingModal({
  isOpen,
  orderId,
  orderCode,
  onClose,
}: OrderLiveTrackingModalProps) {
  const [snapshot, setSnapshot] = useState<OrderTrackingSnapshot | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [liveConnected, setLiveConnected] = useState(false);
  const [isChatOpen, setIsChatOpen] = useState(false);

  const loadSnapshot = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const res = await trackingService.getOrderTracking(orderId);
      if (!res.isSuccess || !res.data) {
        throw new Error(res.message ?? 'Không thể tải thông tin theo dõi đơn hàng.');
      }
      setSnapshot(res.data);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không thể tải bản đồ theo dõi.');
    } finally {
      setLoading(false);
    }
  }, [orderId]);

  useEffect(() => {
    if (!isOpen) return;
    void loadSnapshot();
  }, [isOpen, loadSnapshot]);

  // SignalR live subscription for ShipperLocationUpdated
  useEffect(() => {
    if (!isOpen || !orderId) return;

    let disposed = false;
    const connection = new HubConnectionBuilder()
      .withUrl(getHubUrl(), {
        accessTokenFactory: () => tokenStore.get() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000])
      .configureLogging(LogLevel.Error)
      .build();

    connection.on('ShipperLocationUpdated', (payload: OrderLiveLocationEvent) => {
      if (disposed || payload.orderId !== orderId) return;
      setSnapshot((prev) =>
        prev
          ? {
              ...prev,
              shipperId: payload.shipperId,
              shipperName: payload.shipperName,
              shipperVehicleType: payload.vehicleType,
              shipperVehiclePlate: payload.vehiclePlate,
              shipperLatitude: payload.latitude,
              shipperLongitude: payload.longitude,
              lastLocationUpdatedAt: payload.updatedAt,
            }
          : prev
      );
    });

    connection.onreconnected(async () => {
      if (disposed) return;
      try {
        const joined = await connection.invoke<boolean>('JoinOrderTracking', orderId);
        if (!disposed) setLiveConnected(Boolean(joined));
      } catch {
        if (!disposed) setLiveConnected(false);
      }
    });

    connection.onclose(() => {
      if (!disposed) setLiveConnected(false);
    });

    connection
      .start()
      .then(async () => {
        if (disposed) return;
        const joined = await connection.invoke<boolean>('JoinOrderTracking', orderId);
        if (!disposed) setLiveConnected(Boolean(joined));
      })
      .catch(() => {
        if (!disposed) setLiveConnected(false);
      });

    return () => {
      disposed = true;
      setLiveConnected(false);
      if (connection.state === 'Connected') {
        connection.invoke('LeaveOrderTracking', orderId).catch(() => undefined);
      }
      connection.stop().catch(() => undefined);
    };
  }, [isOpen, orderId]);

  useEffect(() => {
    if (!isOpen) return;
    const handleKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', handleKey);
    return () => window.removeEventListener('keydown', handleKey);
  }, [isOpen, onClose]);

  const points = useMemo(() => {
    if (!snapshot) return [];
    const list: [number, number][] = [];
    if (isValidCoord(snapshot.restaurantLatitude, snapshot.restaurantLongitude)) {
      list.push([snapshot.restaurantLatitude, snapshot.restaurantLongitude]);
    }
    if (isValidCoord(snapshot.shipperLatitude, snapshot.shipperLongitude)) {
      list.push([snapshot.shipperLatitude!, snapshot.shipperLongitude!]);
    }
    if (isValidCoord(snapshot.shippingLatitude, snapshot.shippingLongitude)) {
      list.push([snapshot.shippingLatitude!, snapshot.shippingLongitude!]);
    }
    return list;
  }, [snapshot]);

  if (!isOpen) return null;

  const hasRestaurant = isValidCoord(snapshot?.restaurantLatitude, snapshot?.restaurantLongitude);
  const hasShipper = isValidCoord(snapshot?.shipperLatitude, snapshot?.shipperLongitude);
  const hasCustomer = isValidCoord(snapshot?.shippingLatitude, snapshot?.shippingLongitude);
  const routeLine: [number, number][] = [];
  if (hasRestaurant) routeLine.push([snapshot!.restaurantLatitude, snapshot!.restaurantLongitude]);
  if (hasShipper) routeLine.push([snapshot!.shipperLatitude!, snapshot!.shipperLongitude!]);
  if (hasCustomer) routeLine.push([snapshot!.shippingLatitude!, snapshot!.shippingLongitude!]);

  const defaultCenter: [number, number] = points[0] ?? [16.0544, 108.2022];

  return (
    <div className="fixed inset-0 z-[125] flex items-center justify-center p-4" role="presentation">
      <button
        type="button"
        aria-label="Đóng bản đồ theo dõi"
        className="absolute inset-0 bg-slate-950/60 backdrop-blur-sm"
        onClick={onClose}
      />
      <section
        role="dialog"
        aria-modal="true"
        aria-labelledby="live-tracking-title"
        className="relative z-10 flex max-h-[92vh] w-full max-w-3xl flex-col overflow-hidden rounded-2xl bg-white shadow-2xl"
      >
        <header className="flex items-start justify-between gap-4 border-b border-slate-100 px-5 py-4">
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 id="live-tracking-title" className="font-display text-lg font-bold text-slate-900">
                Theo dõi trực tiếp #{orderCode}
              </h2>
              <span
                className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-[11px] font-bold ${
                  liveConnected
                    ? 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-200'
                    : 'bg-slate-100 text-slate-600'
                }`}
              >
                <Radio size={12} className={liveConnected ? 'animate-pulse text-emerald-600' : ''} />
                {liveConnected ? 'Realtime GPS' : 'Đang kết nối...'}
              </span>
            </div>
            {snapshot && (
              <p className="mt-1 text-xs font-medium text-slate-500">
                Trạng thái: <strong className="text-slate-800">{STATUS_LABELS[String(snapshot.status)] ?? snapshot.status}</strong>
                {snapshot.estimatedDeliveryTime && (
                  <>
                    {' '}· Dự kiến giao:{' '}
                    {new Date(snapshot.estimatedDeliveryTime).toLocaleTimeString('vi-VN', {
                      hour: '2-digit',
                      minute: '2-digit',
                    })}
                  </>
                )}
              </p>
            )}
          </div>

          <div className="flex items-center gap-1.5">
            <button
              type="button"
              onClick={() => void loadSnapshot()}
              disabled={loading}
              title="Làm mới tọa độ"
              className="rounded-lg p-2 text-slate-500 transition hover:bg-slate-100 disabled:opacity-40"
            >
              <RefreshCw size={16} className={loading ? 'animate-spin' : ''} />
            </button>
            <button
              type="button"
              aria-label="Đóng"
              onClick={onClose}
              className="rounded-lg p-2 text-slate-500 transition hover:bg-slate-100"
            >
              <X size={18} />
            </button>
          </div>
        </header>

        <div className="overflow-y-auto p-5 space-y-4">
          {loading && !snapshot ? (
            <p className="py-12 text-center text-sm text-slate-500">Đang tải dữ liệu định vị...</p>
          ) : error && !snapshot ? (
            <div role="alert" className="rounded-xl border border-red-200 bg-red-50 p-4 text-sm text-red-700">
              {error}
            </div>
          ) : snapshot ? (
            <>
              {/* Map */}
              <div className="relative h-80 overflow-hidden rounded-2xl border border-slate-200">
                <MapContainer
                  center={defaultCenter}
                  zoom={13}
                  scrollWheelZoom
                  style={{ width: '100%', height: '100%' }}
                >
                  <FitBoundsHelper points={points} />
                  <TileLayer
                    attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
                    url="https://tile.openstreetmap.de/{z}/{x}/{y}.png"
                  />

                  {routeLine.length >= 2 && (
                    <Polyline
                      positions={routeLine}
                      pathOptions={{ color: '#E8441A', weight: 3, dashArray: '8 8', opacity: 0.75 }}
                    />
                  )}

                  {hasRestaurant && (
                    <CircleMarker
                      center={[snapshot.restaurantLatitude, snapshot.restaurantLongitude]}
                      radius={9}
                      pathOptions={{ color: '#fff', weight: 3, fillColor: '#E8441A', fillOpacity: 1 }}
                    >
                      <Tooltip permanent={false}>Nhà hàng: {snapshot.restaurantName}</Tooltip>
                    </CircleMarker>
                  )}

                  {hasCustomer && (
                    <CircleMarker
                      center={[snapshot.shippingLatitude!, snapshot.shippingLongitude!]}
                      radius={9}
                      pathOptions={{ color: '#fff', weight: 3, fillColor: '#0284c7', fillOpacity: 1 }}
                    >
                      <Tooltip permanent={false}>Điểm giao hàng của bạn</Tooltip>
                    </CircleMarker>
                  )}

                  {hasShipper && (
                    <CircleMarker
                      center={[snapshot.shipperLatitude!, snapshot.shipperLongitude!]}
                      radius={11}
                      pathOptions={{ color: '#fff', weight: 3, fillColor: '#10b981', fillOpacity: 1 }}
                    >
                      <Tooltip permanent>
                        🛵 {snapshot.shipperName || 'Tài xế'}
                      </Tooltip>
                    </CircleMarker>
                  )}
                </MapContainer>

                {/* Legend */}
                <div className="pointer-events-none absolute bottom-3 left-3 z-[400] flex flex-wrap gap-2 rounded-xl bg-white/95 px-3 py-1.5 text-[11px] font-semibold text-slate-700 shadow-md backdrop-blur-xs">
                  <span className="inline-flex items-center gap-1">
                    <span className="h-2.5 w-2.5 rounded-full bg-[#E8441A]" /> Quán
                  </span>
                  <span className="inline-flex items-center gap-1">
                    <span className="h-2.5 w-2.5 rounded-full bg-emerald-500" /> Tài xế
                  </span>
                  <span className="inline-flex items-center gap-1">
                    <span className="h-2.5 w-2.5 rounded-full bg-sky-600" /> Bạn
                  </span>
                </div>
              </div>

              {/* Shipper Card */}
              {snapshot.shipperName ? (
                <div className="flex flex-wrap items-center justify-between gap-4 rounded-xl border border-emerald-200 bg-emerald-50/60 p-4">
                  <div className="flex items-center gap-3">
                    <span className="flex h-11 w-11 items-center justify-center rounded-xl bg-emerald-600 text-white shadow-xs">
                      <Bike size={20} />
                    </span>
                    <div>
                      <p className="font-semibold text-slate-900">{snapshot.shipperName}</p>
                      <p className="mt-0.5 text-xs text-slate-600">
                        {snapshot.shipperVehicleType}
                        {snapshot.shipperVehiclePlate ? ` · ${snapshot.shipperVehiclePlate}` : ''}
                      </p>
                      <p className="mt-1 flex items-center gap-1 text-[11px] text-emerald-800">
                        <Clock3 size={11} />
                        {snapshot.lastLocationUpdatedAt
                          ? `Cập nhật GPS lúc ${new Date(snapshot.lastLocationUpdatedAt).toLocaleTimeString('vi-VN')}`
                          : 'Tài xế chưa chia sẻ tọa độ GPS trực tiếp'}
                      </p>
                    </div>
                  </div>
                  <div className="flex flex-wrap items-center gap-2">
                    <button
                      type="button"
                      onClick={() => setIsChatOpen(true)}
                      className="inline-flex items-center gap-1.5 rounded-xl border border-emerald-300 bg-white px-3.5 py-2 text-xs font-bold text-emerald-700 shadow-xs transition hover:bg-emerald-50"
                    >
                      <MessageCircle size={14} />
                      Nhắn tài xế
                    </button>
                    {snapshot.shipperPhone && (
                      <a
                        href={`tel:${snapshot.shipperPhone}`}
                        className="inline-flex items-center gap-1.5 rounded-xl bg-emerald-600 px-3.5 py-2 text-xs font-bold text-white shadow-xs transition hover:bg-emerald-700"
                      >
                        <Phone size={14} />
                        Gọi tài xế
                      </a>
                    )}
                  </div>
                </div>
              ) : (
                <div className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
                  {String(snapshot.dispatchStatus) === 'NoDriverFound' || String(snapshot.dispatchStatus) === '3'
                    ? 'Hiện chưa tìm thấy tài xế khả dụng. Nhà hàng và bộ phận điều phối đang xử lý.'
                    : 'Hệ thống đang tìm kiếm và điều phối tài xế gần nhà hàng nhất cho đơn của bạn...'}
                </div>
              )}

              {/* Route Addresses */}
              <div className="grid gap-3 text-xs sm:grid-cols-2">
                <div className="rounded-xl border border-slate-100 bg-slate-50/80 p-3.5">
                  <p className="flex items-center gap-1.5 font-bold text-orange-600">
                    <Store size={14} /> Lấy món tại
                  </p>
                  <p className="mt-1 font-semibold text-slate-900">{snapshot.restaurantName}</p>
                  <p className="mt-0.5 text-slate-500">{snapshot.restaurantAddress}</p>
                </div>
                <div className="rounded-xl border border-slate-100 bg-slate-50/80 p-3.5">
                  <p className="flex items-center gap-1.5 font-bold text-sky-600">
                    <MapPin size={14} /> Giao tới
                  </p>
                  <p className="mt-1 text-slate-700">{snapshot.shippingAddress}</p>
                </div>
              </div>
            </>
          ) : null}
        </div>
      </section>
      <OrderChatModal
        isOpen={isChatOpen}
        orderId={orderId}
        orderCode={orderCode}
        senderContext="Customer"
        initialChannel={ORDER_CHAT_CHANNEL.CUSTOMER_SHIPPER}
        allowChannelSwitch
        onClose={() => setIsChatOpen(false)}
      />
    </div>
  );
}
