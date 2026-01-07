    using System;
    using System.Activities;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.Xrm.Sdk;
    using Microsoft.Xrm.Sdk.Query;
    using Microsoft.Xrm.Sdk.Workflow;

    namespace CopyLeadsTimeline
    {
 
        public class CopyActivitiesWorkflow : CodeActivity
        {
            [Input("Opportunity")]
            [ReferenceTarget("opportunity")]
            public InArgument<EntityReference> OpportunityRef { get; set; }

            protected override void Execute(CodeActivityContext context)
            {
                var tracing = context.GetExtension<ITracingService>();
                tracing.Trace("CopyActivitiesWorkflow: Started.");

                var wfContext = context.GetExtension<IWorkflowContext>();
                var svcFactory = context.GetExtension<IOrganizationServiceFactory>();
                var service = svcFactory.CreateOrganizationService(wfContext.InitiatingUserId);

                try
                {
                    // input parameters
                    EntityReference oppRef = OpportunityRef.Get(context);
                

                    if (oppRef == null && string.Equals(wfContext.PrimaryEntityName, "opportunity", StringComparison.OrdinalIgnoreCase))
                    {
                        oppRef = new EntityReference("opportunity", wfContext.PrimaryEntityId);
                    }

                    if (oppRef == null)
                    {
                        tracing.Trace("Opportunity reference not provided. Exiting.");
                        return;
                    }

                    // Retrieve opportunity to get originatingleadid + owner 
                    var opp = service.Retrieve("opportunity", oppRef.Id, new ColumnSet("originatingleadid", "ownerid"));

                    Guid leadId = opp.GetAttributeValue<EntityReference>("originatingleadid").Id;
                    if (leadId == null)
                    {
                        tracing.Trace("No originating lead. Exiting.");
                        return;
                    }
                    var oppOwner = opp.GetAttributeValue<EntityReference>("ownerid");

                    tracing.Trace("Originating Lead = {0}", leadId);

                    // Call the core logic
                    CopyAllActivities(service, tracing, leadId, oppRef.Id, oppOwner);

                    tracing.Trace("CopyActivitiesWorkflow: Completed.");
                }
                catch (Exception ex)
                {
                    tracing.Trace("Unhandled error: {0}", ex.ToString());
                    throw new InvalidPluginExecutionException("Error in CopyActivitiesWorkflow: " + ex.Message, ex);
                }
            }

        
            private void CopyAllActivities(IOrganizationService service, ITracingService tracing, Guid leadId, Guid opportunityId, EntityReference opportunityOwner)
            {
                // Query activitypointer (includes phonecall, email, task, appointmnts)
                var query = new QueryExpression("activitypointer")
                {
                    ColumnSet = new ColumnSet("activityid", "activitytypecode")
                };
                query.Criteria.AddCondition("regardingobjectid", ConditionOperator.Equal, leadId);

                var activities = service.RetrieveMultiple(query).Entities;
                tracing.Trace("Found {0} activities for Lead {1}", activities.Count, leadId);

                // OOTB Fields to skip when copying
                var doNotCopy = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "activityid","createdon","modifiedon","overriddencreatedon",
                    "createdby","modifiedby","ownerid","statecode","statuscode","versionnumber",
                    "organizationid","messageid","activitypartyid"
                };
                // loops through every activity and stores its type
                foreach (var pointer in activities)
                {
                    try
                    {
                        // Get activity type like Email, PhoneCall etc.
                        string activityEntity = pointer.GetAttributeValue<string>("activitytypecode");
                        if (string.IsNullOrWhiteSpace(activityEntity))
                        {
                            tracing.Trace("Skipping activity with no type.");
                            continue;
                        }

                        // Retrieve full record from the child activity entity
                        var source = service.Retrieve(activityEntity, pointer.Id, new ColumnSet(true));
                        tracing.Trace("Processing {0} {1}", activityEntity, pointer.Id);

                        //Creates a new entity of same type 
                        var copy = new Entity(activityEntity);

                        foreach (var attr in source.Attributes.ToList())
                        {
                            string name = attr.Key;

                            // Skip system/ID fields
                            if (doNotCopy.Contains(name) || name.Equals("regardingobjectid", StringComparison.OrdinalIgnoreCase))
                                continue;

                            //  activityparty fields like to, from etc
                            if (IsActivityPartyField(activityEntity, name))
                            {
                                // Cast Attribute Value as Entity collection
                                var oldParties = attr.Value as EntityCollection;
                                if (oldParties != null)
                                {

                                  //  Creates a new collection that will hold the cloned activity parties for the copied activity.
                                    var newParties = new EntityCollection();
                                    foreach (var oldParty in oldParties.Entities)
                                    {
                                        var partyRef = oldParty.GetAttributeValue<EntityReference>("partyid");

                                        // Skip if party is the Lead (prevents duplicates in the closed lead timeline)
                                        if (partyRef != null &&
                                            partyRef.LogicalName == "lead" &&
                                            partyRef.Id == leadId)
                                            continue;

                                        var newParty = new Entity("activityparty");

                                        if (partyRef != null)
                                            newParty["partyid"] = partyRef;

                                        foreach (var pAttr in oldParty.Attributes)
                                        {
                                            // individual unique guids
                                            if (pAttr.Key.Equals("activitypartyid", StringComparison.OrdinalIgnoreCase) ||
                                                pAttr.Key.Equals("partyid", StringComparison.OrdinalIgnoreCase))
                                                continue;

                                            newParty[pAttr.Key] = pAttr.Value;
                                        }
                                        // prevent emp empty records
                                        if (newParty.Attributes.Count > 0)
                                            newParties.Entities.Add(newParty);
                                    }
                                    // handle collected participants 
                                    if (newParties.Entities.Count > 0)
                                        copy[name] = newParties;
                                }
                            }
                            else
                            {
                                // Regular attribute 
                                copy[name] = attr.Value;
                            }
                        }

                        // Repoint regarding to the Opportunity
                        copy["regardingobjectid"] = new EntityReference("opportunity", opportunityId);

                        // Set owner same as opportunity owner 
                        if (opportunityOwner != null)
                            copy["ownerid"] = opportunityOwner;

                        // Creates Entity
                        var createdId = service.Create(copy);
                    

                    // Preserve state and status
                    var stateCode = source.GetAttributeValue<OptionSetValue>("statecode");
                    var statusCode = source.GetAttributeValue<OptionSetValue>("statuscode");

                    if (stateCode != null && statusCode != null)
                    {
                        var setState = new Microsoft.Crm.Sdk.Messages.SetStateRequest
                        {
                            EntityMoniker = new EntityReference(activityEntity, createdId),
                            State = stateCode,
                            Status = statusCode
                        };
                        service.Execute(setState);
                    }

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
