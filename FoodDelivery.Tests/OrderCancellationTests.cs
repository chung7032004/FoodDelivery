using FoodDelivery.Entities;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.StateMachine;

namespace FoodDelivery.Tests;

public class OrderCancellationTests
{
    [Theory]
    [InlineData(OrderStatus.Pending, true)]
    [InlineData(OrderStatus.WaitingCustomerDecision, true)]
    [InlineData(OrderStatus.Confirmed, true)]
    [InlineData(OrderStatus.Preparing, false)]
    [InlineData(OrderStatus.ReadyForPickup, false)]
    [InlineData(OrderStatus.Shipping, false)]
    public void CustomerCanCancelOnlyBeforePreparationStarts(OrderStatus status, bool canCancel)
    {
        var stateMachine = new OrderStateMachine();
        var order = new Order { OrderDetail = new OrderDetail { Status = status } };

        Assert.Equal(
            canCancel,
            stateMachine.CanTransition(status, OrderAction.CancelByCustomer, ActorRole.Customer, order));
    }

    [Fact]
    public void RestaurantCanCancelBeforeOrDuringPreparation()
    {
        var stateMachine = new OrderStateMachine();
        var order = new Order { OrderDetail = new OrderDetail { Status = OrderStatus.Preparing } };

        Assert.True(stateMachine.CanTransition(
            OrderStatus.Preparing,
            OrderAction.CancelByRestaurant,
            ActorRole.RestaurantStaff,
            order));
        Assert.False(stateMachine.CanTransition(
            OrderStatus.ReadyForPickup,
            OrderAction.CancelByRestaurant,
            ActorRole.RestaurantStaff,
            order));
    }

    [Fact]
    public void AdminCanReportOutOfStockWhileOrderIsPending()
    {
        var stateMachine = new OrderStateMachine();
        var order = new Order { OrderDetail = new OrderDetail { Status = OrderStatus.Pending } };

        Assert.True(stateMachine.CanTransition(
            OrderStatus.Pending,
            OrderAction.ReportOutOfStock,
            ActorRole.Admin,
            order));
    }
}
