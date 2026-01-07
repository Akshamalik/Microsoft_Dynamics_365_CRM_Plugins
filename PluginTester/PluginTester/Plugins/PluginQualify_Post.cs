using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Crm.Sdk.Messages;
using System.Globalization;

namespace PluginTester.Plugins
{
    using PluginBase;
    public class PluginQualify_Post:PluginBase
    {
        protected override void ExecutePluginLogic(LocalPluginExecution localPluginExecution)
        {

            try
            {
                if (localPluginExecution == null)
                {
                    throw new InvalidPluginExecutionException("local plugin not initialized correctly");
                }
                IPluginExecutionContext context = localPluginExecution.pluginContext;
                IOrganizationService crmService = localPluginExecution.orgService;
                ITracingService tracingService = localPluginExecution.tracingService;


                //check target is present or not

                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity)
                {
                    if (context.MessageName.ToLower() != "create" && context.Stage != 40) { return; }

                    Entity targetLead = context.InputParameters["Target"] as Entity;
                    QualifyLeadRequest qualifyLead = new QualifyLeadRequest
                    {
                        LeadId = new EntityReference(targetLead.LogicalName, targetLead.Id),
                        Status = new OptionSetValue(3),
                        CreateAccount = true,
                        CreateContact = true,
                        CreateOpportunity = true
                    };

                    QualifyLeadResponse qualifyLeadResponse =(QualifyLeadResponse)crmService.Execute(qualifyLead);
                    tracingService.Trace("Lead Qualified Successfully");
                }
            }
            catch (Exception)
            {
                throw;
            }

        }
    }
}
