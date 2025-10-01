using Rooster.Processing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Rooster.ECommerce.Order.Place
{
    public class PlaceOrderProcess : 
        SubProcessActionProcess<IPlaceOrderSubProcess, IOrder, PlaceOrderEventMeta>, 
        IPlaceOrderProcess
    {
        public PlaceOrderProcess(
            IEnumerable<ISubProcessActionConfig<IPlaceOrderSubProcess>> configs, 
            IEnumerable<IPlaceOrderSubProcess> subProcessActions, 
            IProcessLogging<IOrder> logging)
            : base(configs, subProcessActions, logging)
        {
        }

        protected override Func<IOrder, Task> OnProcessAction(IPlaceOrderSubProcess subProcess) => subProcess.Place;
        protected override Action<IProcessLogging<IOrder>, IOrder> OnProcessActionCompletion(IPlaceOrderSubProcess subProcess) => subProcess.OnPlaceOrderCompletion;
    }
}
