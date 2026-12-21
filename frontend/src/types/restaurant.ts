export type RestaurantApplicationStatus = 0 | 1 | 2;

export interface RestaurantRegistrationRequest {
  name: string;
  address: string;
  phone: string;
  latitude: number;
  longitude: number;
  openTime: string;
  closeTime: string;
}

export interface RestaurantApplication {
  restaurantId: string;
  ownerId: string;
  ownerName: string;
  ownerEmail: string;
  ownerPhone: string;
  name: string;
  address: string;
  phone: string;
  latitude: number;
  longitude: number;
  openTime: string;
  closeTime: string;
  isOpen: boolean;
  applicationStatus: RestaurantApplicationStatus;
  rejectionReason: string | null;
  createdAt: string;
  reviewedAt: string | null;
}

export interface MyRestaurantApplication {
  hasApplication: boolean;
  application: RestaurantApplication | null;
}

export interface RestaurantProfile {
  id: string;
  name: string;
  address: string;
  phone: string;
  isOpen: boolean;
  closingMessage: string | null;
  openTime: string;
  closeTime: string;
  latitude: number;
  longitude: number;
}

export interface PublicRestaurantProfile extends RestaurantProfile {
  averageRating: number;
  reviewCount: number;
}

export interface RestaurantStatus {
  isOpen: boolean;
  closingMessage: string | null;
  updatedAt: string;
}

export type AnalyticsGranularity = 'day' | 'week' | 'month';

export interface RestaurantAnalyticsQuery {
  granularity: AnalyticsGranularity;
  from?: string;
  to?: string;
  topProductsLimit?: number;
  timezoneOffsetMinutes?: number;
}

export interface RestaurantRevenueSummary {
  grossFoodRevenue: number;
  restaurantVoucherDiscount: number;
  platformVoucherDiscount: number;
  netRevenue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  grossMarginPercent: number;
  averageOrderValue: number;
  totalOrders: number;
  completedOrders: number;
  cancelledOrders: number;
  inProgressOrders: number;
  cancellationRatePercent: number;
  ordersMissingCost: number;
  ordersUsingFallbackCost: number;
  costCoveragePercent: number;
  previousNetRevenue: number;
  netRevenueGrowthPercent: number | null;
  previousGrossProfit: number;
  grossProfitGrowthPercent: number | null;
  previousCompletedOrders: number;
  completedOrdersGrowthPercent: number | null;
  previousCancellationRatePercent: number;
  cancellationRateDeltaPercent: number;
}

export interface RestaurantRevenuePoint {
  periodKey: string;
  label: string;
  periodStart: string;
  periodEnd: string;
  grossFoodRevenue: number;
  restaurantVoucherDiscount: number;
  netRevenue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  grossMarginPercent: number;
  totalOrders: number;
  completedOrders: number;
  cancelledOrders: number;
  cancellationRatePercent: number;
  ordersMissingCost: number;
}

export interface TopSellingProduct {
  productId: string;
  productName: string;
  productImage: string;
  categoryName: string;
  currentPrice: number;
  currentCostPrice: number | null;
  quantitySold: number;
  orderCount: number;
  grossRevenue: number;
  netRevenue: number;
  costOfGoodsSold: number;
  grossProfit: number;
  grossMarginPercent: number;
  hasMissingCost: boolean;
  cancelledQuantity: number;
  removedOutOfStockCount: number;
  cancellationImpactRatePercent: number;
}

export interface CancellationActorStat {
  actor: string;
  label: string;
  count: number;
  sharePercent: number;
}

export interface CancellationReasonStat {
  reason: string;
  count: number;
  sharePercent: number;
}

export interface CancellationBreakdown {
  totalOrders: number;
  cancelledOrders: number;
  cancellationRatePercent: number;
  estimatedLostRevenue: number;
  byActor: CancellationActorStat[];
  topReasons: CancellationReasonStat[];
}

export interface PeakHourStat {
  hour: number;
  timeSlotLabel: string;
  totalOrders: number;
  completedOrders: number;
  cancelledOrders: number;
  netRevenue: number;
  grossProfit: number;
  shareOfOrdersPercent: number;
}

export interface DayOfWeekStat {
  dayOfWeek: number;
  label: string;
  totalOrders: number;
  completedOrders: number;
  netRevenue: number;
  grossProfit: number;
}

export interface PeakHourHighlight {
  busiestHour: number;
  busiestHourLabel: string;
  busiestHourOrders: number;
  topRevenueHour: number;
  topRevenueHourLabel: string;
  topRevenueHourAmount: number;
  busiestDayLabel: string;
  busiestDayOrders: number;
}

export interface RestaurantRevenueDashboard {
  restaurantId: string;
  restaurantName: string;
  granularity: AnalyticsGranularity;
  fromDate: string;
  toDate: string;
  timezoneOffsetMinutes: number;
  generatedAtUtc: string;
  summary: RestaurantRevenueSummary;
  series: RestaurantRevenuePoint[];
  topProducts: TopSellingProduct[];
  cancellationBreakdown: CancellationBreakdown;
  peakHours: PeakHourStat[];
  dayOfWeekStats: DayOfWeekStat[];
  peakHourHighlight: PeakHourHighlight | null;
}

