using Rooster.ECommerce.Cart;
using Rooster.ECommerce.Order;
using Rooster.ECommerce.Order.Place;
using Rooster.Entities;
using Rooster.Services;
using Rooster.Services.Extensions;
using Rooster.Web.ECommerce.Order;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Rooster.Web.ECommerce.Orders
{
    public class OrderModelService : IOrderModelService
    {
        private readonly ICartToPlacementConvertor _cartToPlacementConvertor;
        private readonly IPlacements _placements;
        private readonly IPlaceOrderProcess _placeOrderProcess;
        private readonly ICartApiService _cart;
        private readonly IUserContext _userContext;
        private readonly ICartService _cartService;

        public OrderModelService(
            ICartToPlacementConvertor cartToPlacementConvertor,
            IUserContext userContext,
            IPlacements placements,
            IPlaceOrderProcess placeOrderProcess,
            ICartApiService cartApiService,
            ICartService cartService)
        {
            _cartToPlacementConvertor = cartToPlacementConvertor;
            _placements = placements;
            _placeOrderProcess = placeOrderProcess;
            _cart = cartApiService;
            _userContext = userContext;
            _cartService = cartService;
        }

        public PlacementModelNeeds GetOrder(Guid orderId)
        {
            var placement = _placements.GetAsync(orderId).Result;
            var placementModelNeeds = (IPlacementModelNeeds)placement;

            PlacementModelNeeds placementModelNeed = new PlacementModelNeeds
            {
                PurchaseDate = placementModelNeeds.PurchaseDate.UtcToCstTime(),
                BillingProfileRaw = placementModelNeeds.BillingProfileRaw,
                ShippingRateRaw = placementModelNeeds.ShippingRateRaw,
                PaymentProviderTransid = placementModelNeeds.PaymentProviderTransid,
                PaymentProviderType = placementModelNeeds.PaymentProviderType,
                AvalaraTransactionCode = placementModelNeeds.AvalaraTransactionCode,
                OrderItems = placementModelNeeds.OrderItems,
                BillingProfile = placementModelNeeds.BillingProfile,
                ShippingProfile = placementModelNeeds.ShippingProfile,
                SubTotal = placementModelNeeds.SubTotal,
                TaxTotal = placementModelNeeds.TaxTotal,
                TaxRate = placementModelNeeds.TaxRate,
                ShippingTotal = placementModelNeeds.ShippingTotal,
                DiscountTotal = placementModelNeeds.DiscountTotal,
                ShippingRateId = placementModelNeeds.ShippingRateId,
                OrderType = placementModelNeeds.OrderType,
                OrderStatus = placementModelNeeds.OrderStatus,
                TransectionDescription = placementModelNeeds.TransectionDescription,
                ShippingProfileRaw = placementModelNeeds.ShippingProfileRaw,
                Number = placementModelNeeds.Number
            };

            return placementModelNeed;
        }

        public void ArchiveOrders(IEnumerable<Guid> ids)
        {
            foreach (var id in ids)
            {
                _placements.ArchiveOrder(id, _userContext.Id, DateTime.UtcNow);
            }

        }

        public void UnarchiveOrders(IEnumerable<Guid> ids)
        {
            foreach (var id in ids)
            {
                _placements.ArchiveOrder(id, _userContext.Id, null);
            }
        }

        public OrderListViewModel GetList(OrderListParameters parameters)
        {
            OrderListViewModel orderListViewModel = new OrderListViewModel(parameters.Filter, parameters.FromOrderDate, parameters.ToOrderDate);
            var placements = _placements.GetAllAsync().Result;
            var orders = placements.Cast<IOrderModelNeeds>().ToList();

            if (orders != null && orders.Any())
            {
                switch (parameters.Filter)
                {
                    case OrderListFilter.UnfulfilledOnly:
                        orders = orders.Where(x =>
                            x.FulfillmentDate == null &&
                            x.Canceled != true &&
                            x.Archived != true).ToList();
                        break;
                    case OrderListFilter.FulfilledOnly:
                        orders = orders.Where(x => x.FulfillmentDate != null &&
                             x.Canceled != true &&
                            x.Archived != true).ToList();
                        break;
                    case OrderListFilter.UnpaidOnly:
                        orders = orders.Where(x =>
                            x.PaymentStatus != OrderPaymentStatus.InvoicePaid &&
                            x.PaymentStatus != OrderPaymentStatus.CCPaid &&
                            x.Canceled != true && x.Archived != true).ToList();
                        break;
                    case OrderListFilter.ArchivedOnly:
                        orders = orders.Where(x => x.Archived == true).ToList();
                        break;
                    case OrderListFilter.CancelledOnly:
                        orders = orders.Where(x => x.Canceled == true).ToList();
                        break;
                    case OrderListFilter.OpenOnly:
                        orders = orders.Where(x =>
                            x.OrderStatus == Order.OrderStatus.Open &&
                            x.Canceled != true && x.Archived != true).ToList();
                        break;
                    default:
                        break;

                }

                if (parameters.FromOrderDate.HasValue &&
                    parameters.ToOrderDate.HasValue &&
                    parameters.FromOrderDate < parameters.ToOrderDate)
                {
                    orders = orders.Where(o => o.PurchaseDate >= parameters.FromOrderDate && o.PurchaseDate < parameters.ToOrderDate.Value.AddDays(1)).ToList();
                }

                foreach (var order in orders.OrderByDescending(o => o.OrderNumber))
                {
                    orderListViewModel.Orders.Add(new OrderModel
                    {
                        Id = order.Id,
                        OrderNumber = order.OrderNumber,
                        PurchaseDate = order.PurchaseDate.UtcToCstTime(),
                        Email = order.Email,
                        OrganzationName = order.OrganzationName,
                        ItemCount = order.ItemCount,
                        Amount = order.Amount,
                        PaymentStatus = order.PaymentStatus,
                        ShippingStatus = order.ShippingStatus,
                        FulfillmentDate = order.FulfillmentDate,
                        OrderStatus = order.Canceled ? Order.OrderStatus.Canceled : order.OrderStatus
                    });
                }
            }
            return orderListViewModel;

        }

        public OrderListViewModel GetListBySearchId(string Id, string searchType, string listFilter = null)
        {
            OrderListFilter orderListFilter = listFilter == null ? OrderListFilter.OpenOnly : Enum.Parse<OrderListFilter>(listFilter);
            var listParameters = new OrderListParameters(orderListFilter, null, null);

            OrderListViewModel orderListViewModel = new OrderListViewModel(OrderListFilter.All, null, null);
            //var placements = _placements.GetAllAsync().Result;
            //var orders = placements.Cast<IOrderModelNeeds>().ToList();
            var orders = GetList(listParameters).Orders;
            //as List<IOrderModelNeeds>

            if (orders != null && orders.Any())
            {
                if (searchType.Trim() == "Organization")
                {
                    orders = orders.Where(x => x.OrganzationName == Id).ToList();
                }
                else if (searchType.Trim() == "Email")
                {
                    orders = orders.Where(x => x.Email == Id).ToList();
                }
                else if (searchType.Trim() == "OrderNumber")
                {
                    //    orders = orders.Where(x => x.OrderNumber == Convert.ToInt32(Id)).ToList();
                    //}
                    //else
                    //{
                    orders = orders.Where(x => x.Id == Guid.Parse(Id)).ToList();
                }
                foreach (var order in orders)
                {
                    orderListViewModel.Orders.Add(new OrderModel
                    {
                        Id = order.Id,
                        OrderNumber = order.OrderNumber,
                        PurchaseDate = order.PurchaseDate.UtcToCstTime(),
                        Email = order.Email,
                        OrganzationName = order.OrganzationName,
                        ItemCount = order.ItemCount,
                        Amount = order.Amount,
                        PaymentStatus = order.PaymentStatus,
                        ShippingStatus = order.ShippingStatus,
                        FulfillmentDate = order.FulfillmentDate,
                        OrderStatus = order.OrderStatus
                    });
                }
            }
            return orderListViewModel;

        }

        public SearchResultListViewModel SearchOrder(string searchStringValue, string listFilter = null)
        {
            //var placements = _placements.GetAllAsync().Result;
            //var orders = placements.Cast<IOrderModelNeeds>().ToList();

            OrderListFilter orderListFilter = listFilter == null ? OrderListFilter.OpenOnly : Enum.Parse<OrderListFilter>(listFilter);
            var listParameters = new OrderListParameters(orderListFilter, null, null);
            var searchString = searchStringValue.ToUpper();
            SearchResultListViewModel adminSearchResult = new SearchResultListViewModel();
            var orders = GetList(listParameters);
            var organizationOrder = orders.Orders.Where(x => x.OrganzationName.ToUpper().Contains(searchString)).ToList();
            var emailOrder = orders.Orders.Where(x => x.Email.ToUpper().Contains(searchString)).ToList();
            var orderByOrderNumber = orders.Orders.Where(x => x.OrderNumber.ToString().Contains(searchString)).ToList();
            List<SearchResult> adminSearches = new List<SearchResult>();
            if (organizationOrder != null && organizationOrder.Any())
            {
                foreach (var orgOrder in organizationOrder)
                {
                    var adminSearch = new SearchResult()
                    {
                        Id = orgOrder.Id,
                        Name = orgOrder.OrganzationName.ToString(),
                        Type = "Organization",
                    };
                    if (!adminSearches.Any(x => x.Name == adminSearch.Name))
                    {
                        adminSearches.Add(adminSearch);
                    }
                }
                adminSearchResult.SearchResults.AddRange(adminSearches);
                adminSearches.Clear();
            }
            if (emailOrder != null && emailOrder.Any())
            {
                foreach (var emailOrderItem in emailOrder)
                {
                    var adminSearch = new SearchResult()
                    {
                        Id = emailOrderItem.Id,
                        Name = emailOrderItem.Email.ToString(),
                        Type = "Email",
                    };
                    if (!adminSearches.Any(x => x.Name == adminSearch.Name))
                    {
                        adminSearches.Add(adminSearch);
                    }
                }
                adminSearchResult.SearchResults.AddRange(adminSearches);
                adminSearches.Clear();
            }
            if (orderByOrderNumber != null && orderByOrderNumber.Any())
            {
                foreach (var orderNumber in orderByOrderNumber)
                {
                    var adminSearch = new SearchResult()
                    {
                        Id = orderNumber.Id,
                        Name = orderNumber.OrderNumber.ToString(),
                        Type = "OrderNumber",
                    };
                    adminSearches.Add(adminSearch);
                }
                adminSearchResult.SearchResults.AddRange(adminSearches);
                adminSearches.Clear();
            }
            return adminSearchResult;
        }

        public async Task<Rooster.ECommerce.Order.IOrder> PlaceDeliveryOrder(Guid shippingprofileid, Guid billingprofileid, string referralcodeid, string shippingrateid, Guid userId, string instructions)
        {
            await _cart.ChangeShippingProfile(shippingprofileid);
            await _cart.ChangeBillingProfile(billingprofileid);
            await _cart.ApplyShippingRate(shippingrateid);

            if (referralcodeid != null && referralcodeid.Length == 6)
                await _cart.ApplyReferralCode(referralcodeid);

            var order = await _cartToPlacementConvertor.ConvertUserCart(userId, instructions);
            await _placeOrderProcess.ProcessAsync(order);

            return order;
        }

        public async Task<Rooster.ECommerce.Order.IOrder> PlacePickupOrder(int pickupLocationId, Guid billingProfileId, string referralCodeId, Guid userId, string instructions)
        {
            var cart = await _cartService.ChangePickupLocationAsync(pickupLocationId);
            cart = await _cart.ChangeBillingProfile(billingProfileId);

            if (referralCodeId != null && referralCodeId.Length == 6)
                await _cart.ApplyReferralCode(referralCodeId);

            var order = await _cartToPlacementConvertor.ConvertUserCart(userId, instructions);
            await _placeOrderProcess.ProcessAsync(order);
            return order;
        }
    }
}
