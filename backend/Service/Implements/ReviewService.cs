using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.DTOs.Review;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.Common;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoodDelivery.Service.Implements
{
    public class ReviewService : IReviewService
    {
        private readonly IUnitOfWork _unitOfWork;
        private readonly IReviewRepository _reviewRepository;
        private readonly INotificationService _notificationService;
        private readonly IUserRepository _userRepository;
        private readonly ILogger<ReviewService> _logger;

        public ReviewService(
            IReviewRepository reviewRepository,
            IUnitOfWork unitOfWork,
            INotificationService notificationService,
            IUserRepository userRepository,
            ILogger<ReviewService>? logger = null)
        {
            _reviewRepository = reviewRepository; 
            _unitOfWork = unitOfWork;
            _notificationService = notificationService;
            _userRepository = userRepository;
            _logger = logger ?? NullLogger<ReviewService>.Instance;
        }

        public async Task<Result> AddReviewAsync(ReviewCreateDto request, Guid customerId)
        {
            if (request.Rating < 1 || request.Rating > 5)
                return Result.Failure("RATING_INVALID", "Xếp hạng phải nằm trong khoảng từ 1 đến 5.");
            var orderItem = await _reviewRepository.GetOrderItemWithOrderAsync(request.OrderItemId);
            if (orderItem == null)
                return Result.Failure("ORDER_ITEM_NOT_FOUND","Không tìm thấy món ăn trong đơn hàng.");
            if (orderItem.Order.CustomerId != customerId)
                return Result.Failure("FORBIDDEN", "Món ăn này không thuộc đơn hàng của bạn.");
            if (orderItem.Order.OrderDetail?.Status != OrderStatus.Completed)
                return Result.Failure("ORDER_NOT_COMPLETED", "Chỉ có thể đánh giá đơn hàng đã giao.", 409);
            if (orderItem.IsRemoved)
                return Result.Failure("ORDER_ITEM_NOT_REVIEWABLE", "Không thể đánh giá món đã bị loại khỏi đơn hàng.");
            if (await _reviewRepository.ExistsByOrderItemIdAsync(request.OrderItemId))
                return Result.Failure("ORDER_ITEM_ALREADY_REVIEWED", "Món ăn này trong đơn hàng đã được đánh giá.", 409);
            var review = new Review
            {
                OrderItemId = request.OrderItemId,
                ProductId = orderItem.ProductId,
                CustomerId = customerId,
                RestaurantId = orderItem.Order.RestaurantId,
                Rating = request.Rating,
                Comment = NormalizeComment(request.Comment),
                CreatedAt = DateTime.UtcNow
            };
            await _reviewRepository.AddAsync(review);
            await _unitOfWork.SaveChangesAsync();

            await NotifyAdminsAsync(new[] { (orderItem.ProductName, request.Rating) });
            return Result.Success();
        }

        public async Task<Result> AddOrderReviewsAsync(Guid orderId, OrderReviewCreateDto request, Guid customerId)
        {
            if (request is null || request.Items is null || request.Items.Count == 0)
                return Result.Failure("REVIEW_ITEMS_REQUIRED", "Vui lòng đánh giá ít nhất một món.");
            if (request.Items.Any(item => item.Rating < 1 || item.Rating > 5))
                return Result.Failure("RATING_INVALID", "Xếp hạng phải nằm trong khoảng từ 1 đến 5.");
            if (request.Items.Select(item => item.OrderItemId).Distinct().Count() != request.Items.Count)
                return Result.Failure("DUPLICATE_ORDER_ITEMS", "Danh sách có món bị lặp.");

            var order = await _reviewRepository.GetOrderForReviewAsync(orderId);
            if (order == null)
                return Result.Failure("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.", 404);
            if (order.CustomerId != customerId)
                return Result.Failure("FORBIDDEN", "Đơn hàng này không thuộc về bạn.", 403);
            if (order.OrderDetail?.Status != OrderStatus.Completed)
                return Result.Failure("ORDER_NOT_COMPLETED", "Chỉ có thể đánh giá đơn hàng đã giao.", 409);

            var orderItems = order.OrderItems.ToDictionary(item => item.Id);
            var reviews = new List<Review>(request.Items.Count);
            var notificationItems = new List<(string ProductName, int Rating)>(request.Items.Count);

            foreach (var itemRequest in request.Items)
            {
                if (!orderItems.TryGetValue(itemRequest.OrderItemId, out var orderItem))
                    return Result.Failure("ORDER_ITEM_NOT_FOUND", "Món này không thuộc đơn hàng.");
                if (orderItem.IsRemoved)
                    return Result.Failure("ORDER_ITEM_NOT_REVIEWABLE", "Không thể đánh giá món đã bị loại khỏi đơn hàng.");
                if (orderItem.Review != null)
                    return Result.Failure("ORDER_ITEM_ALREADY_REVIEWED", "Món ăn này trong đơn hàng đã được đánh giá.", 409);

                reviews.Add(new Review
                {
                    OrderItemId = orderItem.Id,
                    ProductId = orderItem.ProductId,
                    CustomerId = customerId,
                    RestaurantId = order.RestaurantId,
                    Rating = itemRequest.Rating,
                    Comment = NormalizeComment(itemRequest.Comment),
                    CreatedAt = DateTime.UtcNow
                });
                notificationItems.Add((orderItem.ProductName, itemRequest.Rating));
            }

            await _reviewRepository.AddRangeAsync(reviews);
            await _unitOfWork.SaveChangesAsync();
            await NotifyAdminsAsync(notificationItems);
            return Result.Success();
        }

        private static string? NormalizeComment(string? comment) =>
            string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();

        private async Task NotifyAdminsAsync(IEnumerable<(string ProductName, int Rating)> items)
        {
            try
            {
                var admins = await _userRepository.GetUsersByRoleAsync("admin");
                foreach (var item in items)
                {
                    var ratingStars = string.Concat(Enumerable.Range(0, item.Rating).Select(_ => "⭐"));
                    foreach (var admin in admins)
                    {
                        var notificationRequest = new NotificationRequest
                        {
                            Title = "Khách hàng đã để lại đánh giá",
                            Message = $"Khách hàng vừa đánh giá sản phẩm {item.ProductName}: {ratingStars} ({item.Rating}/5)",
                            Type = (int)NotificationType.REVIEW,
                            Link = "/admin/reviews"
                        };
                        await _notificationService.CreateNotificationAsync(admin.Id, notificationRequest);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send review notifications to admins");
            }
        }
        public async Task<Result<PagedResponse<ReviewHistoryResponseDto>>> GetMyReviewsAsync(Guid customerId, int page, int pageSize)
        {
            pageSize = pageSize > 100 ? 100 : pageSize < 1 ? 10 : pageSize;
            page = page < 1 ? 1 : page;
            var reviews = await _reviewRepository.GetMyReviewAsync(customerId, page, pageSize);
            var reviewsResponse = reviews.Select(r => new ReviewHistoryResponseDto
            {
                Id = r.Id,
                ProductName = r.Product.Name,
                productId = r.ProductId,
                ProductImageUrl = r.Product.ProductImages
                    .OrderByDescending(i => i.IsMain)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault(),
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt,
                IsHidden = r.IsHidden
            }).ToList();
            var totalCount = await _reviewRepository.MyTotalCountReviewAsync(customerId);
            var responseMeta = new PaginationMeta(
                Page: page,
                PageSize: pageSize,
                TotalCount: totalCount,
                TotalPages: (int)Math.Ceiling((double)totalCount / pageSize)
            );
            var response = new PagedResponse<ReviewHistoryResponseDto>(
                Meta: responseMeta,
                Data: reviewsResponse
            );
            return Result<PagedResponse<ReviewHistoryResponseDto>>.Success(response);
        }
        public async Task<Result<PagedResponse<ProductReviewDto>>> GetReviewsAsync(Guid productId, int page, int pageSize)
        {
            pageSize = pageSize > 100 ? 100 : pageSize < 1 ? 10 : pageSize;
            page = page < 1 ? 1 : page;
            var reviews = await _reviewRepository.GetProductReviewsAsync(productId,page,pageSize);
            var reviewsResponse = reviews.Select(r=> new ProductReviewDto
            {
                CustomerName = r.Customer.FullName, 
                AvatarUrl = r.Customer.AvatarUrl,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt
            }).ToList();
            var totalCount = await _reviewRepository.TotalCountReviewByProductAsync(productId);
            var responseMeta = new PaginationMeta(
                Page : page,
                PageSize : pageSize,
                TotalCount : totalCount,
                TotalPages : (int)Math.Ceiling((double)totalCount/pageSize)
            );
            var response = new PagedResponse<ProductReviewDto>(
                Meta : responseMeta,
                Data : reviewsResponse
            );
            return Result<PagedResponse<ProductReviewDto>>.Success(response);
        }
        public async Task<Result> UpdateReviewAsync(Guid customerId, Guid reviewId, ReviewUpdateDto request)
        {
            if (request.Rating < 1 || request.Rating > 5)
                return Result.Failure("RATING_INVALID", "Xếp hạng phải nằm trong khoảng từ 1 đến 5.");
            var review = await _reviewRepository.GetByIdAsync(reviewId);
            if(review == null) 
                return Result.Failure("REVIEW_NOT_FOUND", "Không tìm thấy đánh giá.");
            if(review.CustomerId != customerId) 
                return Result.Failure("FORBIDDEN", "Đánh giá này không thuộc đơn hàng của bạn.");
            var timeLimit = review.CreatedAt.AddDays(3);
            if(DateTime.UtcNow > timeLimit) 
                return Result.Failure("REVIEW_EDIT_EXPIRED","Đã quá thời hạn 3 ngày để chỉnh sửa đánh giá này.");
            review.Comment = NormalizeComment(request.Comment);
            review.Rating = request.Rating;
            review.UpdatedAt = DateTime.UtcNow;
            await _reviewRepository.UpdateAsync(review);
            await _unitOfWork.SaveChangesAsync();
            return Result.Success();
        }
        public async Task<Result> DeleteReviewAsync(Guid customerId, Guid reviewId)
        {
            var review = await _reviewRepository.GetByIdAsync(reviewId);
            if(review == null) 
                return Result.Failure("REVIEW_NOT_FOUND", "Không tìm thấy đánh giá.");
            if(review.CustomerId != customerId) 
                return Result.Failure("FORBIDDEN", "Bạn không có quyền xóa đánh giá này.");
            await _reviewRepository.DeleteAsync(review);
            await _unitOfWork.SaveChangesAsync();
            return Result.Success();
        }
        public async Task<Result<PagedResponse<AdminReviewDto>>> GetAllReviewsAsync(int ? rating, bool ? isHidden, int page, int pageSize)
        {
            pageSize = pageSize > 100 ? 100 : pageSize < 1 ? 20 : pageSize;
            page = page < 1 ? 1 : page;
            var reviews = await _reviewRepository.GetAllReviewsAsync(rating,isHidden,page,pageSize);
            var reviewsResponse = reviews.Select(r=> new AdminReviewDto
            {
                Id = r.Id,
                ProductName = r.Product.Name, 
                AvatarUrl = r.Customer.AvatarUrl,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt,
                IsHidden = r.IsHidden,
                CustomerId = r.CustomerId,
                CustomerName = r.Customer.FullName,
                OrderItemId = r.OrderItemId,
            }).ToList();
            var totalCount = await _reviewRepository.TotalCountReviewAsync(rating, isHidden);
            var responseMeta = new PaginationMeta(
                Page : page,
                PageSize : pageSize,
                TotalCount : totalCount,
                TotalPages : (int)Math.Ceiling((double)totalCount/pageSize)
            );
            var response = new PagedResponse<AdminReviewDto>(
                Meta : responseMeta,
                Data : reviewsResponse
            );
            return Result<PagedResponse<AdminReviewDto>>.Success(response);
        }
        public async Task<Result> HideReviewAsync(Guid reviewId)
        {
            var review = await _reviewRepository.GetByIdAsync(reviewId);
            if(review == null)
            {
                return Result.Failure("REVIEW_NOT_FOUND","Không tìm thấy đánh giá.");
            }
            if (review.IsHidden)
            {
                return Result.Failure("REVIEW_ALREADY_HIDDEN","Đánh giá này đã bị ẩn trước đó rồi");
            }
            review.IsHidden = true;
            await _reviewRepository.UpdateAsync(review);
            await _unitOfWork.SaveChangesAsync();
            return Result.Success();
        }
        public async Task<ReviewReportDto> GetReviewReportAsync(Guid? productId)
        {
            return await _reviewRepository.GetReviewReportAsync(productId);
        }
        public async Task<Result> DeleteAsync(Guid reviewId)
        {
            var review = await _reviewRepository.GetByIdAsync(reviewId);
            if(review == null)
            {
                return Result.Failure("REVIEW_NOT_FOUND","Không tìm thấy đánh giá.");
            }
            await _reviewRepository.DeleteAsync(review);
            await _unitOfWork.SaveChangesAsync();
            return Result.Success();
        }
        
    }        
}