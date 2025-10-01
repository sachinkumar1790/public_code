using Microsoft.Extensions.DependencyInjection;
using Rooster.Processing;

namespace Rooster.ECommerce.Order.Place
{
    public static class PlaceOrderProcessRegistration
    {
        public static void RegisterPlaceOrderProcessing(this IServiceCollection services)
        {
			// order of transient subprocesses 
			services.AddProcess<IPlaceOrderSubProcess, OrderValidationSubProcesses>(1);
			services.AddProcess<IPlaceOrderSubProcess, AssignNumberSubProcess>(2);
			services.AddProcess<IPlaceOrderSubProcess, Discounts.DiscountSubProcesses>(3);
			services.AddProcess<IPlaceOrderSubProcess, Taxes.TaxProcesses>(4);
			services.AddProcess<IPlaceOrderSubProcess, Shipping.ShippingProcesses>(5);
			services.AddProcess<IPlaceOrderSubProcess, Billing.BillingSubProcesses>(6);
			services.AddProcess<IPlaceOrderSubProcess, SaveToDbSubProcesses>(7);
			services.AddProcess<IPlaceOrderSubProcess, Inventory.OrderInventorySubProcess>(8);
			services.AddProcess<IPlaceOrderSubProcess, Archival.ArchivalProcesses>(9);
			services.AddProcess<IPlaceOrderSubProcess, Emails.OrderEmailProcesses>(10);

			services.AddTransient<IPlaceOrderProcess, PlaceOrderProcess>();
        }
    }
}
