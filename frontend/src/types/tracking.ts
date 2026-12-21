export interface OrderLiveLocationEvent {
  orderId: string;
  shipperId: string;
  shipperName: string;
  vehicleType: string;
  vehiclePlate: string;
  latitude: number;
  longitude: number;
  updatedAt: string;
}

export interface OrderTrackingSnapshot {
  orderId: string;
  orderCode: string;
  status: number | string;
  dispatchStatus: number | string;
  estimatedDeliveryTime: string | null;

  restaurantId: string;
  restaurantName: string;
  restaurantAddress: string;
  restaurantLatitude: number;
  restaurantLongitude: number;

  shippingAddress: string;
  shippingLatitude: number | null;
  shippingLongitude: number | null;

  shipperId: string | null;
  shipperName: string | null;
  shipperPhone: string | null;
  shipperVehicleType: string | null;
  shipperVehiclePlate: string | null;
  shipperLatitude: number | null;
  shipperLongitude: number | null;
  lastLocationUpdatedAt: string | null;
}

export interface ShipperOrderOffer {
  orderId: string;
  orderCode: string;
  restaurantName: string;
  restaurantAddress: string;
  customerName: string;
  shippingAddress: string;
  subtotal: number;
  shippingFee: number;
  totalAmount: number;
  prepMinutes: number | null;
  distanceToRestaurantKm: number | null;
  offeredAt: string;
  expiresAt: string;
  remainingSeconds: number;
}
