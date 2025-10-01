using Microsoft.Extensions.DependencyInjection;
using Rooster.ECommerce.Cart;
using Rooster.ECommerce.Order;
using Rooster.ECommerce.Order.Place;
using Rooster.ECommerce.Order.Finalize;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Rooster.Archival;
using Rooster.Processing;
using Rooster.ECommerce.Cart.Finalize;
using Rooster.ECommerce.Shipping;
using Rooster.ECommerce.Order.Update;
using Rooster.ECommerce.Order.UpdateOrderItem;
using Rooster.ECommerce.ReturnOrder;
using Rooster.ECommerce.ReturnOrder.Authorize;
using Rooster.ECommerce.ReturnOrder.Cancel;
using Rooster.ECommerce.ReturnOrder.Place;
using Rooster.ECommerce.ReturnOrder.Finalize;
using Rooster.ECommerce.ReturnOrder.Update;
using Rooster.ECommerce.ReturnOrder.Archive;
using Rooster.ECommerce.ReturnOrder.Unarchive;
using Rooster.ECommerce.Subscriptions.AuthorizeReturnSubscription;
using Rooster.ECommerce.Subscriptions;
using Rooster.ECommerce.Subscriptions.FinalizeReturn;
using Rooster.ECommerce.Subscriptions.CancelReturn;
using Rooster.ECommerce.Subscriptions.PayUnpaid;
using Rooster.ECommerce.Subscriptions.PlaceReturn;
using Rooster.ECommerce.Subscriptions.CreateMonthly;
using Rooster.Extensions.RazorLight;
using Rooster.ECommerce.Pickups;
using Rooster.ECommerce.Cart.CreateIntent;

namespace Rooster.ECommerce
{
    public static class RegisterECommerceDependencies
    {
		public static void ECommerceDependenciesRegister(this IServiceCollection services)
		{
			services.AddScoped<IArchiveSerializer, ArchiveSerializer<Order.Archival.OrderArchive>>();
			services.AddArchivalServices();

			services.AddScoped<Pricing.ISubscriptionPricing, Pricing.SubscriptionPricing>();

			// order of transient subprocesses 
			services.AddTransient<IPickupLocations, PickupLocations>();
			services.AddTransient<ICarts, Carts>();
			services.AddTransient<IPlacements, Placements>();
			services.AddTransient<IOrders, Orders>();
			services.AddTransient<ICustomers, Customers>();
			services.AddTransient<IReturnOrders, ReturnOrders>();
			services.AddTransient<IUsers, Users>();
			services.AddScoped<IOrderProcessLoggingEntries, OrderProcessLogging>();
			services.AddTransient<ICartToPlacementConvertor, CartToPlacementConvertor>();
			services.AddTransient<IPlacementHelper, PlacementHelper>();
			services.AddTransient<Subscriptions.IInvoices, Subscriptions.Subscriptions>();
			services.AddTransient<Shipping.IPackages, Packages>();
			services.AddTransient<Archive.IArchive, Shipping.Archive>();
			services.AddScoped<Subscriptions.SubscriptionPayments>();
			services.AddScoped<RazorLightViewRenderService>();

			services.RegisterWebNeeds();
            services.AddScoped<SubscriptionJobs>();
            services.AddScoped<ISubscriptionJobs,SubscriptionJobs>();

            services.AddScoped<IProcessLogging<ICart>, CartProcessLogging>();
			services.AddScoped<IProcessLogging<IOrder>, OrderProcessLogging>();
			services.AddScoped<IProcessLogging<IReturnOrder>, ReturnOrderProcessLogging>();
			services.AddScoped<IProcessLogging<IReturnInvoice>, ReturnInvoiceProcessLogging>();
			services.AddScoped<IReturnOrderProcessLoggingEntries, ReturnOrderProcessLogging>();

			services.AddScoped<IProcessLogging<IMonthlyInvoiceProcess>, Subscriptions.CreateMonthly.ProcessLogging>();
			services.AddScoped<IProcessLogging<ICustomerUnpaidInvoices>, Subscriptions.PayUnpaid.ProcessLogging>();

			services.RegisterCreateIntentProcessing();
			services.RegisterFinalizeCartProcessing();

			services.RegisterPlaceOrderProcessing();
			services.RegisterUpdateOrderProcessing();
			services.RegisterCancelOrderProcessing();			
			services.RegisterFinalizeOrderProcessing();
			services.RegisterUpdateOrderItemProcessing();

			// return orders
			services.RegisterPlaceReturnOrderProcessing();
			services.RegisterAuthorizeReturnOrderProcessing();
			services.RegisterCancelReturnOrderProcessing();
			services.RegisterFinalizeReturnOrderProcessing();
			services.RegisterUpdateReturnOrderProcessing();
			services.RegisterArchiveReturnOrderProcessing();
			services.RegisterUnarchiveReturnOrderProcessing();

			// subscriptions
			services.RegisterCreateMonthlyInvoiceProcessing();
			services.RegisterPayCustomerUnpaidInvoicesProcessing();

			// subscriptions - returns
			services.RegisterPlaceReturnSubscriptionProcessing();
			services.RegisterAuthorizeReturnSubscriptionProcessing();
			services.RegisterCancelReturnSubscriptionProcessing();
			services.RegisterFinalizeReturnSubscriptionProcessing();
		}

		static void RegisterWebNeeds(this IServiceCollection services)
        {
			services.AddScoped<Web.ECommerce.Subscriptions.ITestHelpersModelService_Needs, Subscriptions.InvoiceTestHelper>();
			services.AddScoped<Web.ECommerce.Returns.IReturnOrder_Process_Needs, ReturnOrders>();
			services.AddScoped<Web.ECommerce.Returns.IReturnList_Needs, ReturnOrders>();
			services.AddScoped<Web.ECommerce.Subscriptions.IReturnInvoice_Process_Needs, Subscriptions.Subscriptions>();
		}
	}
}
