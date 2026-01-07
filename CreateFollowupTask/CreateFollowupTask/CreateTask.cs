using System;
using System.ServiceModel;
using Microsoft.Xrm.Sdk;

namespace CreateFollowupTask
{
    public class CreateTask : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            if(!IsValid(serviceProvider)) return;
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (!IsValidContext(context)) return;

            try
            {
                Entity followup = CreateFollowUpTask(context);
                IOrganizationService service = GetOrganizationService(serviceProvider, context.UserId);
                service.Create(followup);
            }
            catch (FaultException<OrganizationServiceFault> ex)
            {
                throw new InvalidPluginExecutionException("An error occurred in the CreateTask plug-in.", ex);
            }
        }

        private bool IsValidContext(IPluginExecutionContext context)
        {
            return context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity && entity.LogicalName == "lead";
        }

        private Entity CreateFollowUpTask(IPluginExecutionContext context)
        {
            Entity followup = new Entity("task");
            if (!IsValid(followup["subject"]))
            {
                followup["subject"] = "Send e-mail to the new customer.";
            }
            if (!IsValid(followup["description"]))
            {
                followup["description"] = "Follow up with the customer. Check if there are any new issues that need resolution.";
            }
            if (!IsValid(followup["scheduledstart"]))
            {
                followup["scheduledstart"] = DateTime.Now.AddDays(1);
            }
            if (!IsValid(followup["scheduledend"]))
            {
                followup["scheduledend"] = DateTime.Now.AddDays(3);
            }
            if (!IsValid(followup["category"]))
            {
                followup["category"] = context.PrimaryEntityName;
            }
            if (context.OutputParameters.Contains("id"))
            {
                followup["regardingobjectid"] = new EntityReference("lead", new Guid(context.OutputParameters["id"].ToString()));
            }
            return followup;
        }

        private IOrganizationService GetOrganizationService(IServiceProvider serviceProvider, Guid userId)
        {
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            return serviceFactory.CreateOrganizationService(userId);
        }

        private bool IsValid(object attribute)
        {
            return attribute != null && attribute.ToString() != "" && attribute.ToString() != "null" && attribute.ToString() != "undefined";
        }
    }
}
