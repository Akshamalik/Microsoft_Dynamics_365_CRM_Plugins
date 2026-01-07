using System;
using System.Xml;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace PluginTester.Plugins
{
    public class ValidateApplication : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            IPluginExecutionContext context;
            IOrganizationServiceFactory serviceFactory;
            IOrganizationService service;
            ITracingService tracing;
            Entity appType, marketingList;
            EntityReference marketingListRef;
            bool isDynamic, isMember;
            string fetchXml,modifiedFetch;
            XmlNode entityNode;
            XmlElement filter, condition;
            string waiverStatus;
            try
            {
                context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
                serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                service = serviceFactory.CreateOrganizationService(context.UserId);
                tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

                // Validate input parameters
                if (!context.InputParameters.TryGetValue("Contact", out object contactObj) || !(contactObj is EntityReference contactRef))
                    throw new InvalidPluginExecutionException("Contact reference is required.");
                if (!context.InputParameters.TryGetValue("ApplicationType", out object appTypeObj) || !(appTypeObj is EntityReference applicationTypeRef))
                    throw new InvalidPluginExecutionException("ApplicationType reference is required.");
                waiverStatus = (string)context.InputParameters["WaiverStatus"];
                if (!IsValid(waiverStatus))
                {
                    waiverStatus = "In Progress"; // Default value if not provided so it works for application entity
                }
                //tracing.Trace($"WaiverStatus: {waiverStatus}");
                // Retrieve Application Type to get marketing list and validate it
                appType = service.Retrieve("fixer_applicationtype", applicationTypeRef.Id, new ColumnSet("fixer_marketinglist"));
                marketingListRef = appType.GetAttributeValue<EntityReference>("fixer_marketinglist");
                if (!IsValid(marketingListRef)) return;
               
                // Retrieve marketing list and ensure it's dynamic and validate it
                marketingList = service.Retrieve("list", marketingListRef.Id, new ColumnSet("type", "query"));
                isDynamic = marketingList.GetAttributeValue<bool>("type"); // true = dynamic
                if(!IsValid(isDynamic)) return; 
                //Fetch the xml from marketing list
                fetchXml = marketingList.GetAttributeValue<string>("query");
                if(!IsValid(fetchXml)) return;
                // Modify FetchXML to filter by contactid
                XmlDocument doc = new XmlDocument();
                doc.LoadXml(fetchXml);
                entityNode = doc.SelectSingleNode("//entity");
                filter = doc.CreateElement("filter");
                filter.SetAttribute("type", "and");
                condition = doc.CreateElement("condition");
                condition.SetAttribute("attribute", "contactid");
                condition.SetAttribute("operator", "eq");
                condition.SetAttribute("value", contactRef.Id.ToString());
                filter.AppendChild(condition);
                entityNode.AppendChild(filter);
                modifiedFetch = doc.OuterXml;
                FetchExpression fetch = new FetchExpression(modifiedFetch);
                EntityCollection result = service.RetrieveMultiple(fetch);
                isMember = result.Entities.Count > 0;
                tracing.Trace($"Dynamic list check result: Contact {(isMember ? "found" : "not found")} in dynamic list.");
                if (!isMember && (waiverStatus=="In Progress" || waiverStatus=="Completed"))
                  throw new InvalidPluginExecutionException("Validation failed: This Contact is not part of the Marketing List associated with the selected Application Type.");
            }
            catch (Exception ex)
            {
                throw new InvalidPluginExecutionException("Error in contact validation: " + ex.Message);
            }
        }
        private bool IsValid(object attribute)
        {
            string functionName = "IsValid";
            bool isValid = false;

            try
            {
                // Validate the attribute and return true or false accordingly
                if (attribute != null && attribute.ToString().ToLower() != "null" &&
                    attribute.ToString().ToLower() != "undefined" && !string.IsNullOrWhiteSpace(attribute.ToString()))
                {
                    isValid = true;
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"{functionName} encountered an error: {ex.Message}", ex);
            }

            return isValid;
        }
    }
}
