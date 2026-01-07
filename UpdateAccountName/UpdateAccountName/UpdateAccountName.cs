using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace UpdateAccountName
{
    public class UpdateAccountToUppercase : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            // Obtain the execution context
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            // Check if the update operation contains the Target entity
            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity)
            {
                Entity entity = (Entity)context.InputParameters["Target"];

                // Ensure the entity is of type 'account'
                if (entity.LogicalName != "account")
                {
                    return;
                }

                try
                {
                    // Check if the 'name' attribute is present
                    if (entity.Contains("name") && entity["name"] is string)
                    {
                        entity["name"] = entity["name"].ToString().ToUpper();
                    }

                    // Get the organization service
                    IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                    IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

                    // Update the account entity
                    service.Update(entity);
                }
                catch (FaultException<OrganizationServiceFault> ex)
                {
                    throw new InvalidPluginExecutionException("An error occurred in the UpdateAccountToUppercase plugin.", ex);
                }
            }
        }
    }
}
