using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CopyActivitiesPlugin
{
    public class CopyActivitiesOnOpportunityCreate : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            tracing.Trace("CopyActivitiesOnOpportunityCreate: Plugin started.");

            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            var svcFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            var service = svcFactory.CreateOrganizationService(context.InitiatingUserId);

            try
            {
                if (!string.Equals(context.MessageName, "Create", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(context.PrimaryEntityName, "opportunity", StringComparison.OrdinalIgnoreCase))
                {
                    tracing.Trace("Not opportunity create. Exiting.");
                    return;
                }

                // Get Opportunity Id
                Guid opportunityId = Guid.Empty;
                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity target)
                    opportunityId = target.Id;

                if (opportunityId == Guid.Empty && context.OutputParameters.Contains("id"))
                    opportunityId = (Guid)context.OutputParameters["id"];

                if (opportunityId == Guid.Empty)
                {
                    tracing.Trace("Opportunity Id not found. Exiting.");
                    return;
                }

                // Retrieve opportunity to get originatingleadid + owner
                var opp = service.Retrieve("opportunity", opportunityId, new ColumnSet("originatingleadid", "ownerid"));
                if (!opp.Contains("originatingleadid"))
                {
                    tracing.Trace("No originating lead. Exiting.");
                    return;
                }

                var leadRef = opp.GetAttributeValue<EntityReference>("originatingleadid");
                if (leadRef == null || leadRef.Id == Guid.Empty)
                {
                    tracing.Trace("Invalid originatingleadid. Exiting.");
                    return;
                }

                Guid leadId = leadRef.Id;
                var oppOwner = opp.GetAttributeValue<EntityReference>("ownerid");

                tracing.Trace("Originating Lead = {0}", leadId);

                // Call generic method
                CopyAllActivities(service, tracing, leadId, opportunityId, oppOwner);

                tracing.Trace("CopyActivitiesOnOpportunityCreate: Completed.");
            }
            catch (Exception ex)
            {
                tracing.Trace("Unhandled error: {0}", ex.ToString());
                throw new InvalidPluginExecutionException("Error in CopyActivitiesOnOpportunityCreate plugin: " + ex.Message, ex);
            }
        }

        private void CopyAllActivities(IOrganizationService service, ITracingService tracing, Guid leadId, Guid opportunityId, EntityReference opportunityOwner)
        {
            // Query base activitypointer (includes phonecall, email, task, etc.)
            var query = new QueryExpression("activitypointer")
            {
                ColumnSet = new ColumnSet("activityid", "activitytypecode")
            };
            query.Criteria.AddCondition("regardingobjectid", ConditionOperator.Equal, leadId);

            var activities = service.RetrieveMultiple(query).Entities;
            tracing.Trace("Found {0} activities for Lead {1}", activities.Count, leadId);

            // Fields to skip when copying
            var doNotCopy = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "activityid","createdon","modifiedon","overriddencreatedon",
                "createdby","modifiedby","ownerid","statecode","statuscode","versionnumber",
                "organizationid","messageid","activitypartyid"
            };

            foreach (var pointer in activities)
            {
                try
                {
                    string activityEntity = pointer.GetAttributeValue<string>("activitytypecode");
                    if (string.IsNullOrWhiteSpace(activityEntity))
                    {
                        tracing.Trace("Skipping activity with no type.");
                        continue;
                    }

                    // Retrieve full record from child entity
                    var source = service.Retrieve(activityEntity, pointer.Id, new ColumnSet(true));
                    tracing.Trace("Processing {0} {1}", activityEntity, pointer.Id);

                    var copy = new Entity(activityEntity);

                    foreach (var attr in source.Attributes.ToList())
                    {
                        string name = attr.Key;

                        // Skip system/ID fields
                        if (doNotCopy.Contains(name) || name.Equals("regardingobjectid", StringComparison.OrdinalIgnoreCase))
                            continue;

                        // Handle activityparty fields
                        if (IsActivityPartyField(activityEntity, name))
                        {
                            var oldParties = attr.Value as EntityCollection;
                            if (oldParties != null)
                            {
                                var newParties = new EntityCollection();
                                foreach (var oldParty in oldParties.Entities)
                                {
                                    var partyRef = oldParty.GetAttributeValue<EntityReference>("partyid");

                                    // Skip if party is the Lead
                                    if (partyRef != null &&
                                        partyRef.LogicalName == "lead" &&
                                        partyRef.Id == leadId)
                                        continue;

                                    var newParty = new Entity("activityparty");

                                    if (partyRef != null)
                                        newParty["partyid"] = partyRef;

                                    foreach (var pAttr in oldParty.Attributes)
                                    {
                                        if (pAttr.Key.Equals("activitypartyid", StringComparison.OrdinalIgnoreCase) ||
                                            pAttr.Key.Equals("partyid", StringComparison.OrdinalIgnoreCase))
                                            continue;

                                        newParty[pAttr.Key] = pAttr.Value;
                                    }

                                    if (newParty.Attributes.Count > 0)
                                        newParties.Entities.Add(newParty);
                                }

                                if (newParties.Entities.Count > 0)
                                    copy[name] = newParties;
                            }
                        }
                        else
                        {
                            copy[name] = attr.Value;
                        }
                    }

                    // Set regarding to Opportunity
                    copy["regardingobjectid"] = new EntityReference("opportunity", opportunityId);

                    // Set owner same as opportunity owner
                    if (opportunityOwner != null)
                        copy["ownerid"] = opportunityOwner;

                    var createdId = service.Create(copy);
                    tracing.Trace("Created {0} (copied from {1}) as {2}", activityEntity, pointer.Id, createdId);
                }
                catch (Exception exActivity)
                {
                    tracing.Trace("Error copying activity {0}: {1}", pointer.Id, exActivity.Message);
                }
            }
        }

        private bool IsActivityPartyField(string entityName, string fieldName)
        {
            if (entityName == "email" && (fieldName == "to" || fieldName == "from" || fieldName == "cc" || fieldName == "bcc"))
                return true;
            if (entityName == "phonecall" && (fieldName == "to" || fieldName == "from"))
                return true;
            if (entityName == "appointment" && (fieldName == "requiredattendees" || fieldName == "optionalattendees" || fieldName == "organizer"))
                return true;
            return false;
        }
    }
}
