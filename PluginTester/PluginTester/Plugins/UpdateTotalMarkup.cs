using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace PluginTester.Plugins
{
    public class UpdateTotalMarkup : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = serviceFactory.CreateOrganizationService(context.UserId);

            if (!context.PreEntityImages.Contains("PreImage"))
                return;

            var preImage = (Entity)context.PreEntityImages["PreImage"];

            var rfqRef = preImage.GetAttributeValue<EntityReference>("fixer_rfq");
            int quantity = preImage.GetAttributeValue<int>("fixer_quantity");
            decimal costPerUnit = preImage.GetAttributeValue<Money>("fixer_costperunit")?.Value ?? 0;
            decimal markupPercentage = preImage.GetAttributeValue<decimal>("fixer_markup");

            decimal markupToSubtract = quantity * costPerUnit * (markupPercentage / 100);

            if (rfqRef != null)
            {
                var rfq = service.Retrieve("fixer_rfq", rfqRef.Id, new ColumnSet("fixer_totalmarkupamount"));
                var existingMarkup = rfq.GetAttributeValue<Money>("fixer_totalmarkupamount")?.Value ?? 0;

                rfq["fixer_totalmarkupamount"] = new Money(existingMarkup - markupToSubtract);
                service.Update(rfq);
            }
        }
    }
}
