using Microsoft.AspNetCore.Mvc;
using Rooster.ECommerce.Order;
using Rooster.Filters;
using Rooster.Models;
using Rooster.Services;
using Rooster.Web.ECommerce.Cart;
using System;
using System.Threading.Tasks;

namespace Rooster.Controllers
{
    [Route("checkout")]
    [Access(Permissions.BILLING_FULL)]
    public class CheckoutController : BaseController
    {

        private readonly Web.ECommerce.Order.IOrderModelService _orderModelService;
        private readonly ICartService _cartService;
        private readonly IUserContext _userContext;
        private readonly ICartModelService _cartModelService;

        public CheckoutController(
            Web.ECommerce.Order.IOrderModelService orderModelService,
            IUserContext userContext, ICartService cartService,
            ICartModelService cartModelService
            )
            : base()
        {

            _orderModelService = orderModelService;
            _userContext = userContext;
            _cartService = cartService;
            _cartModelService = cartModelService;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpPost("finalize")]
        public async Task<IActionResult> Review(Guid shippingprofileid, Guid billingprofileid, string referralcodeid, string shippingrateid, string instructions)
        {
            var finalizeCartResponse = await _cartModelService.FinalizeCart();
            if(!finalizeCartResponse.Success)
                return Ok(finalizeCartResponse);

            OrderResultViewModel result = new OrderResultViewModel();
            IOrder order = await _orderModelService.PlaceDeliveryOrder(shippingprofileid, billingprofileid, referralcodeid, shippingrateid, _userContext.Id, instructions);

            _cartService.ClearCart(_userContext.Id);

            result.Success = true;
            result.OrderId = order.Id;

            return Ok(result);
        }

        [HttpPost("finalizepickup")]
        public async Task<IActionResult> ReviewPickup(int pickupLocationId, Guid billingprofileid, string referralcodeid, string instructions)
        {
            var finalizeCartResponse = await _cartModelService.FinalizeCart();
            if (!finalizeCartResponse.Success)
                return Ok(finalizeCartResponse);

            OrderResultViewModel result = new OrderResultViewModel();
            IOrder order = await _orderModelService.PlacePickupOrder(pickupLocationId, billingprofileid, referralcodeid, _userContext.Id, instructions);

            _cartService.ClearCart(_userContext.Id);

            result.Success = true;
            result.OrderId = order.Id;

            return Ok(result);
        }
    }
}