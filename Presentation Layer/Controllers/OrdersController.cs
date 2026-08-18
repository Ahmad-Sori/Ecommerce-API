using Enums;
using Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Business_Layer.Business;
using Presentation_Layer.Extensions;
using Shared.Enums;
using Business_Layer.DTO;
using Business_Layer.Services;
using Stripe;
using Stripe.Checkout;
using StripeEvent = Stripe.Event;
using Stripe.Climate;
using ProjectOrder = Business_Layer.Business.Order;
using ProjectUser = Business_Layer.Business.User;
using Presentation_Layer.Policies;
using Microsoft.AspNetCore.RateLimiting;
using Shared.DTO.Requests;

namespace Presentation_Layer.Controllers;

[ApiController]
[Route("api/orders")]
public class OrdersController : ControllerBase
{
    private readonly WarehouseService _warehouseService;
    private readonly StripePaymentService _stripeService;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(WarehouseService warehouseService, StripePaymentService stripeService, IAuthorizationService authorizationService, ILogger<OrdersController> logger)
    {
        this._warehouseService = warehouseService;
        this._stripeService = stripeService;
        this._authorizationService = authorizationService;
        this._logger = logger;
    }



    [EnableRateLimiting(RateLimitPolicies.Write)]
    [Authorize]
    [HttpPost("{cartId}")]
    public async Task<IActionResult> Add(int cartId)
    {
        Cart cart = await Cart.GetByCartId(cartId);

        if (cart == null)
        {
            return NotFound("Cart Not Found");
        }

        if (!(await _authorizationService.AuthorizeAsync(User, cart, AuthorizationPolicies.ResourceOwnerPolicy)).Succeeded)
        {
            return Forbid();
        }

        CreateOrderOperation op = await ProjectOrder.Create(cart.Id);

        switch (op.Result)
        {
            case EnCreateOrderResult.Success:
                {
                    _logger.LogInformation(
                    "Order created successfully. OrderId: {OrderId}, CartId: {CartId}, UserId: {UserId}, TotalAmount: {TotalAmount}",
                    op.Order!.Id, cart.Id, cart.UserId, op.Order.TotalPrice
                    );

                    return CreatedAtAction(nameof(GetById), new { productId = op.Order!.Id }, op.Order.DTO);
                }

            case EnCreateOrderResult.CartNotFound:
                {
                    return NotFound("Cart Not Found");
                }

            case EnCreateOrderResult.CartIsEmpty:
                {
                    return BadRequest("Cart is empty");
                }

            case EnCreateOrderResult.InvalidPromocode:
                {
                    await cart.RemoveInvalidPromocodesAsync();
                    return BadRequest("One or more promo codes are no longer valid. Your cart has been updated to remove them");
                }

            case EnCreateOrderResult.DemandExceededQuantity:
                {
                    await cart.SyncCartQuantityWithProductQuantityAsync();
                    return BadRequest("The requested quantity exceeds available stock. Your cart has been updated accordingly");
                }

            default:
                return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }
    }



    [EnableRateLimiting(RateLimitPolicies.UserRead)]
    [Authorize]
    [HttpGet("{orderId}")]
    public async Task<IActionResult> GetById(int orderId)
    {
        ProjectOrder order = await ProjectOrder.GetById(orderId);

        if (order == null)
        {
            return NotFound("Order not found");
        }

        if (!(await _authorizationService.AuthorizeAsync(User, order.UserId, AuthorizationPolicies.AdminOrOwnerPolicy)).Succeeded)
        {
            return Forbid();
        }

        return Ok(order.DTO);
    }



    [EnableRateLimiting(RateLimitPolicies.UserRead)]
    [Authorize]
    [HttpGet("{orderId}/items")]
    public async Task<IActionResult> GetOrderItems(int orderId)
    {
        ProjectOrder order = await ProjectOrder.GetById(orderId);

        if (order == null)
        {
            return NotFound("Order not found");
        }

        if (!(await _authorizationService.AuthorizeAsync(User, order.UserId, AuthorizationPolicies.AdminOrOwnerPolicy)).Succeeded)
        {
            return Forbid();
        }

        return Ok(await OrderItem.GetByOrderId(orderId) ?? []);
    }



    [EnableRateLimiting(RateLimitPolicies.UserRead)]
    [Authorize]
    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetOrdersByUserId(int userId)
    {
        ProjectUser user = await ProjectUser.Get(userId);

        if (user == null)
        {
            return NotFound("User not found");
        }

        if (!(await _authorizationService.AuthorizeAsync(User, userId, AuthorizationPolicies.AdminOrOwnerPolicy)).Succeeded)
        {
            return Forbid();
        }

        return Ok(await ProjectOrder.GetByUserId(userId) ?? []);
    }



    [EnableRateLimiting(RateLimitPolicies.CreatePaymentSession)]
    [Authorize]
    [HttpPost("{orderId}/pay")]
    public async Task<IActionResult> CreateCheckout([FromBody] PaymentRequest request, int orderId)
    {
        ProjectOrder order = await ProjectOrder.GetById(orderId);

        if (order == null)
        {
            return NotFound("Order not found");
        }

        if (!(await _authorizationService.AuthorizeAsync(User, order, AuthorizationPolicies.ResourceOwnerPolicy)).Succeeded)
        {
            return Forbid();
        }

        if (order.Status != EnOrderStatus.Pending)
        {
            _logger.LogWarning("Payment request rejected for OrderId: {OrderId}. Current status: {Status}",
                order.Id, order.Status);

            return BadRequest("This order is no longer eligible for payment processing");
        }

        Payment payment = await Payment.GetActivePayment(order.Id);

        if (payment != null)
        {
            _logger.LogInformation("Reusing existing payment session for OrderId: {OrderId}, PaymentId: {PaymentId}",
                order.Id, payment.Id);

            return Ok(new { sessionUrl = payment.SessionUrl });
        }

        if (!await _warehouseService.Health())
        {
            _logger.LogError("Payment checkout aborted: Warehouse service health check failed for OrderId: {OrderId}",
                order.Id);
            return Problem("Payment Processing Failed", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var sessionResult = await _stripeService.CreateCheckoutSessionAsync(
            request.SuccessUrl,
            request.CancelUrl,
            order.TotalPrice
        );

        if (!sessionResult.Success)
        {
            _logger.LogError("Stripe Checkout Session creation failed for OrderId: {OrderId}.",
                order.Id);

            return Problem("Payment Processing Failed", statusCode: StatusCodes.Status500InternalServerError);
        }

        payment = new Payment(order, sessionResult.SessionId, sessionResult.SessionUrl);

        if (!await payment.Save())
        {
            _logger.LogCritical("Failed to save payment record to database for OrderId: {OrderId}, StripeSessionId: {SessionId}",
                order.Id, sessionResult.SessionId);

            return Problem("Payment Processing Failed", statusCode: StatusCodes.Status500InternalServerError);
        }

        _logger.LogInformation("Payment Checkout Session created. OrderId: {OrderId}, UserId: {UserId}, Amount: {Amount}, SessionId: {SessionId}",
            order.Id, order.UserId, order.TotalPrice, sessionResult.SessionId);

        return Ok(new { sessionUrl = sessionResult.SessionUrl });
    }



    [EnableRateLimiting(RateLimitPolicies.Webhook)]
    [AllowAnonymous]
    [HttpPost("handle-webhook")]
    public async Task<IActionResult> HandleWebhook()
    {
        var json = await new StreamReader(HttpContext.Request.Body).ReadToEndAsync();

        if (!Request.Headers.TryGetValue("Stripe-Signature", out var signatureHeader))
        {
            _logger.LogWarning("Potential unauthorized Webhook attempt from IP: {IP}", HttpContext.GetIp());
            return BadRequest("Something went wrong");
        }

        var webhookSecretKey = Environment.GetEnvironmentVariable("StripeWebhookKey");

        StripeEvent stripeEvent;

        try
        {
            stripeEvent = EventUtility.ConstructEvent(json, signatureHeader, webhookSecretKey);
        }
        catch (StripeException e)
        {
            _logger.LogWarning("Suspicious Webhook hit missing Stripe-Signature from IP: {IP}", HttpContext.GetIp());
            return BadRequest("Something went wrong");
        }

        switch (stripeEvent.Type)
        {
            case EventTypes.CheckoutSessionExpired:
                {
                    if (stripeEvent.Data.Object is not Session expiredSession)
                    {
                        _logger.LogWarning("Invalid payload for CheckoutSessionExpired. EventId: {EventId}", stripeEvent.Id);
                        break;
                    }

                    Payment expiredPayment = await Payment.GetById(expiredSession.Id);

                    if (expiredPayment != null && expiredPayment.Status == EnPaymentStatus.Pending)
                    {
                        await expiredPayment.Cancel();
                        _logger.LogInformation("Cancelled expired payment session. SessionId: {SessionId}", expiredSession.Id);
                    }

                    break;
                }

            case EventTypes.CheckoutSessionCompleted:
                {
                    if (stripeEvent.Data.Object is not Session session)
                    {
                        _logger.LogWarning("Invalid payload for CheckoutSessionCompleted. EventId: {EventId}", stripeEvent.Id);
                        break;
                    }

                    Payment payment = await Payment.GetById(session.Id);

                    if (payment == null)
                    {
                        _logger.LogWarning("Payment record not found for SessionId: {SessionId}", session.Id);
                        break;
                    }

                    if (payment.Status != EnPaymentStatus.Pending)
                    {
                        _logger.LogInformation("Payment SessionId: {SessionId} is already processed or locked.", session.Id);
                        break;
                    }

                    bool isPaid = string.Equals(session.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase);

                    if (!isPaid)
                    {
                        await payment.Cancel();
                        _logger.LogWarning("Checkout session completed without 'paid' status. SessionId: {SessionId}", session.Id);
                        break;
                    }

                    if (!await _warehouseService.ReserveProductsInWarehouseAsync(payment.OrderId))
                    {
                        _logger.LogCritical("Warehouse reservation failed for OrderId: {OrderId}. Attempting automatic refund for PaymentIntentId: {PaymentIntentId}",
                        payment.OrderId, session.PaymentIntentId);

                        var refundResult = await _stripeService.RefundPaymentAsync(session.PaymentIntentId);

                        if (!refundResult.Success)
                        {
                            _logger.LogCritical("CRITICAL CRASH: Automatic refund failed for OrderId: {OrderId}, PaymentIntentId: {PaymentIntentId}, ErrorMessage: {Message}. Manual intervention required!",
                            payment.OrderId, session.PaymentIntentId, refundResult.ErrorMessage);

                            return Problem("Warehouse reservation and refund processing failed", statusCode: StatusCodes.Status500InternalServerError);
                        }

                        _logger.LogInformation("Refund processed and payment cancelled for OrderId: {OrderId}", payment.OrderId);
                        await payment.Cancel();
                        break;
                    }

                    if (!await payment.Complete())
                    {

                        _logger.LogCritical("Failed to mark Payment as Complete in database for PaymentId: {PaymentId}", payment.Id);
                        return Problem("Internal Server Error", statusCode: StatusCodes.Status500InternalServerError);
                    }

                    break;
                }
        }

        return Ok();

    }
}
