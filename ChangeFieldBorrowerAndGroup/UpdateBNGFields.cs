using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace ChangeFieldBorrowerAndGroup
{
    public class UpdateBNGFields : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            if (context.Depth > 1)
            {
                tracing.Trace("Depth > 1, exiting to prevent infinite loop");
                return;
            }
            try
            {
                string entityName = context.PrimaryEntityName;
                string lookupFieldName = string.Empty;
                bool needsBorrowerMatching = false;

                // Map triggering entity to the corresponding lookup field on Borrower & Group
                switch (entityName)
                {
                    case "xrm_jsa":
                        lookupFieldName = "xrm_jsa";
                        HandleOtherEntities(service, context, tracing, "xrm_jsastatusnew");
                        return;
                    case "xrm_judicialcases":
                        lookupFieldName = "xrm_judicialcase";
                        needsBorrowerMatching = true;
                        break;
                    case "xrm_judicialaction":
                        lookupFieldName = "xrm_judicialact";
                        needsBorrowerMatching = true;
                        break;
                    case "xrm_rtlposaschedule":
                        HandlePosaExpiry(service, context, tracing);
                        return;
                    case "xrm_repaymentstermletter":
                        HandleOtherEntities(service, context, tracing, "xrm_rtl");
                        return;
                    case "xrm_repaymentstermletteraddendum":
                        HandleOtherEntities(service, context, tracing, "xrm_rtladdendum");
                        return;
                    case "xrm_deedofsale":
                        HandleOtherEntities(service, context, tracing, "xrm_dos");
                        return;
                    case "xrm_executeddocument":
                        HandleExecutedDocuments(service, context, tracing);
                        return;
                    case "xrm_posaextension":
                        HandlePosaExpiry(service, context, tracing);
                        return;
                    default:
                        tracing.Trace("Entity {0} is not handled by this plugin.", entityName);
                        return;
                }

                EntityReference oldGroupRef = null;
                EntityReference newGroupRef = null;
                EntityReference oldBorrowerRef = null;
                EntityReference newBorrowerRef = null;
                Guid recordId = Guid.Empty;

                if (context.MessageName.Equals("Create", StringComparison.OrdinalIgnoreCase))
                {
                    if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity)
                    {
                        recordId = entity.Id;
                        newGroupRef = entity.GetAttributeValue<EntityReference>("xrm_group");
                        if (needsBorrowerMatching)
                            newBorrowerRef = entity.GetAttributeValue<EntityReference>("xrm_borrower");
                    }
                }
                else if (context.MessageName.Equals("Update", StringComparison.OrdinalIgnoreCase))
                {
                    if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity)
                    {
                        recordId = entity.Id;

                        if (entity.Contains("xrm_group"))
                            newGroupRef = entity.GetAttributeValue<EntityReference>("xrm_group");

                        if (needsBorrowerMatching && entity.Contains("xrm_borrower"))
                            newBorrowerRef = entity.GetAttributeValue<EntityReference>("xrm_borrower");

                        if (context.PreEntityImages.Contains("PreImage"))
                        {
                            var preImage = (Entity)context.PreEntityImages["PreImage"];
                            oldGroupRef = preImage.GetAttributeValue<EntityReference>("xrm_group");

                            if (needsBorrowerMatching)
                                oldBorrowerRef = preImage.GetAttributeValue<EntityReference>("xrm_borrower");

                            // If no new group was specified, use the old one
                            if (newGroupRef == null)
                                newGroupRef = oldGroupRef;

                            if (needsBorrowerMatching && newBorrowerRef == null)
                                newBorrowerRef = oldBorrowerRef;
                        }
                    }
                }
                else if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
                {
                    recordId = context.PrimaryEntityId;

                    if (context.PreEntityImages.Contains("PreImage"))
                    {
                        var preImage = (Entity)context.PreEntityImages["PreImage"];
                        oldGroupRef = preImage.GetAttributeValue<EntityReference>("xrm_group");

                        if (needsBorrowerMatching)
                            oldBorrowerRef = preImage.GetAttributeValue<EntityReference>("xrm_borrower");
                    }
                }

                // --- Process Old Borrower (when borrower changed in Update) ---
                if (needsBorrowerMatching && oldBorrowerRef != null && newBorrowerRef != null &&
                    oldBorrowerRef.Id != newBorrowerRef.Id && oldGroupRef != null)
                {
                    tracing.Trace("Borrower changed from {0} to {1}. Clearing lookup for old borrower.", oldBorrowerRef.Id, newBorrowerRef.Id);
                    UpdateLookupForBorrowerGroup(service, lookupFieldName, entityName, oldGroupRef.Id, oldBorrowerRef, tracing);
                }

                // --- Process Old Group (on Update/Delete when group changed) ---
                if (oldGroupRef != null && newGroupRef != null && oldGroupRef.Id != newGroupRef.Id)
                {
                    tracing.Trace("Group changed from {0} to {1}. Updating lookup for old group.", oldGroupRef.Id, newGroupRef.Id);

                    if (needsBorrowerMatching && oldBorrowerRef != null)
                    {
                        UpdateLookupForBorrowerGroup(service, lookupFieldName, entityName, oldGroupRef.Id, oldBorrowerRef, tracing);
                    }
                    else if (!needsBorrowerMatching)
                    {
                        UpdateLookupForGroup(service, lookupFieldName, entityName, oldGroupRef.Id, tracing);
                    }
                }
                else if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase) && oldGroupRef != null)
                {
                    // Handle deletion - clear/update lookup
                    tracing.Trace("Processing deletion for group {0}", oldGroupRef.Id);

                    if (needsBorrowerMatching && oldBorrowerRef != null)
                    {
                        UpdateLookupForBorrowerGroup(service, lookupFieldName, entityName, oldGroupRef.Id, oldBorrowerRef, tracing);
                    }
                    else if (!needsBorrowerMatching)
                    {
                        UpdateLookupForGroup(service, lookupFieldName, entityName, oldGroupRef.Id, tracing);
                    }
                }

                // --- Process New/Current Group (on Create/Update) ---
                if (newGroupRef != null && !context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
                {
                    tracing.Trace("Processing current group {0}", newGroupRef.Id);

                    if (needsBorrowerMatching && newBorrowerRef != null)
                    {
                        UpdateLookupForBorrowerGroup(service, lookupFieldName, entityName, newGroupRef.Id, newBorrowerRef, tracing);
                    }
                    else if (!needsBorrowerMatching)
                    {
                        UpdateLookupForGroup(service, lookupFieldName, entityName, newGroupRef.Id, tracing);
                    }
                }
            }
            catch (Exception ex)
            {
                tracing.Trace("Exception: {0}", ex.ToString());
                throw new InvalidPluginExecutionException("Error in ChangeFieldBorrowerAndGroup Plugin: " + ex.Message, ex);
            }
        }

        private void UpdateLookupForGroup(IOrganizationService service, string lookupFieldName, string childEntityName, Guid groupId, ITracingService tracing)
        {
            // Find the most recent record for this group
            QueryExpression childQuery = new QueryExpression(childEntityName)
            {
                ColumnSet = new ColumnSet(childEntityName + "id", "createdon"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId)
                    }
                },
                Orders = { new OrderExpression("createdon", OrderType.Descending) },
                TopCount = 1
            };

            EntityCollection childRecords = service.RetrieveMultiple(childQuery);
            EntityReference lookupValue = null;

            if (childRecords.Entities.Count > 0)
            {
                var mostRecentRecord = childRecords.Entities[0];
                lookupValue = new EntityReference(childEntityName, mostRecentRecord.Id);
                tracing.Trace("Found most recent {0} record: {1}", childEntityName, mostRecentRecord.Id);
            }
            else
            {
                tracing.Trace("No {0} records found for group {1}. Will clear lookup.", childEntityName, groupId);
            }

            // Update all Borrower & Group records for this group
            QueryExpression borrowerGroupQuery = new QueryExpression("xrm_borrowercustomnn")
            {
                ColumnSet = new ColumnSet(lookupFieldName),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId)
                    }
                }
            };

            EntityCollection borrowerGroups = service.RetrieveMultiple(borrowerGroupQuery);
            tracing.Trace("Found {0} Borrower & Group records for group {1}.", borrowerGroups.Entities.Count, groupId);

            foreach (var borrower in borrowerGroups.Entities)
            {
                Entity updateBorrower = new Entity("xrm_borrowercustomnn", borrower.Id);
                updateBorrower[lookupFieldName] = lookupValue;
                service.Update(updateBorrower);
                tracing.Trace("Updated Borrower & Group {0}: {1} = {2}", borrower.Id, lookupFieldName,
                    lookupValue != null ? lookupValue.Id.ToString() : "null");
            }
        }

        private void UpdateLookupForBorrowerGroup(IOrganizationService service, string lookupFieldName, string childEntityName,
            Guid groupId, EntityReference borrowerRef, ITracingService tracing)
        {
            EntityReference lookupValue = null;

            // Special handling for Judicial Cases - find record with closest next hearing date
            if (childEntityName == "xrm_judicialcases")
            {
                QueryExpression childQuery = new QueryExpression(childEntityName)
                {
                    ColumnSet = new ColumnSet(childEntityName + "id", "xrm_dateofnexthearing", "createdon"),
                    Criteria = new FilterExpression
                    {
                        Conditions =
                        {
                            new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId),
                            new ConditionExpression("xrm_borrower", ConditionOperator.Equal, borrowerRef.Id)
                        }
                    }
                };

                EntityCollection childRecords = service.RetrieveMultiple(childQuery);

                if (childRecords.Entities.Count > 0)
                {
                    DateTime todayUtc = DateTime.UtcNow.Date;
                    Entity selectedRecord = null;
                    DateTime? selectedDate = null;

                    // First, try to find a record with a future hearing date (closest future date)
                    List<(Entity record, DateTime date)> futureRecords = new List<(Entity, DateTime)>();

                    foreach (var record in childRecords.Entities)
                    {
                        DateTime? nextHearing = record.GetAttributeValue<DateTime?>("xrm_dateofnexthearing");
                        if (nextHearing.HasValue)
                        {
                            DateTime candidateUtc = nextHearing.Value.ToUniversalTime().Date;
                            if (candidateUtc >= todayUtc)
                            {
                                futureRecords.Add((record, candidateUtc));
                            }
                        }
                    }

                    if (futureRecords.Count > 0)
                    {
                        // Get the record with the closest future date
                        var closestFuture = futureRecords.OrderBy(x => x.date).First();
                        selectedRecord = closestFuture.record;
                        selectedDate = closestFuture.date;
                        tracing.Trace("Selected Judicial Case {0} with closest future hearing date: {1}",
                            selectedRecord.Id, selectedDate.Value.ToString("yyyy-MM-dd"));
                    }
                    else
                    {
                        // No future dates, find the most recent past date
                        List<(Entity record, DateTime date)> pastRecords = new List<(Entity, DateTime)>();

                        foreach (var record in childRecords.Entities)
                        {
                            DateTime? nextHearing = record.GetAttributeValue<DateTime?>("xrm_dateofnexthearing");
                            if (nextHearing.HasValue)
                            {
                                DateTime candidateUtc = nextHearing.Value.ToUniversalTime().Date;
                                if (candidateUtc < todayUtc)
                                {
                                    pastRecords.Add((record, candidateUtc));
                                }
                            }
                        }

                        if (pastRecords.Count > 0)
                        {
                            // Get the record with the latest past date
                            var latestPast = pastRecords.OrderByDescending(x => x.date).First();
                            selectedRecord = latestPast.record;
                            selectedDate = latestPast.date;
                            tracing.Trace("No future hearing dates. Selected Judicial Case {0} with latest past hearing date: {1}",
                                selectedRecord.Id, selectedDate.Value.ToString("yyyy-MM-dd"));
                        }
                        else
                        {
                            // No dates at all, use the most recently created record
                            selectedRecord = childRecords.Entities.OrderByDescending(e => e.GetAttributeValue<DateTime>("createdon")).First();
                            tracing.Trace("No hearing dates found. Selected most recently created Judicial Case: {0}", selectedRecord.Id);
                        }
                    }

                    if (selectedRecord != null)
                    {
                        lookupValue = new EntityReference(childEntityName, selectedRecord.Id);
                    }
                }
                else
                {
                    tracing.Trace("No {0} records found for group {1} and borrower {2}. Will clear lookup.",
                        childEntityName, groupId, borrowerRef.Id);
                }
            }
            else
            {
                // For other entities (JSA, Judicial Action), find the most recent record by createdon
                QueryExpression childQuery = new QueryExpression(childEntityName)
                {
                    ColumnSet = new ColumnSet(childEntityName + "id", "createdon"),
                    Criteria = new FilterExpression
                    {
                        Conditions =
                        {
                            new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId),
                            new ConditionExpression("xrm_borrower", ConditionOperator.Equal, borrowerRef.Id)
                        }
                    },
                    Orders = { new OrderExpression("createdon", OrderType.Descending) },
                    TopCount = 1
                };

                EntityCollection childRecords = service.RetrieveMultiple(childQuery);

                if (childRecords.Entities.Count > 0)
                {
                    var mostRecentRecord = childRecords.Entities[0];
                    lookupValue = new EntityReference(childEntityName, mostRecentRecord.Id);
                    tracing.Trace("Found most recent {0} record: {1}", childEntityName, mostRecentRecord.Id);
                }
                else
                {
                    tracing.Trace("No {0} records found for group {1} and borrower {2}. Will clear lookup.",
                        childEntityName, groupId, borrowerRef.Id);
                }
            }

            // Update the specific Borrower & Group record for this group + borrower combination
            QueryExpression borrowerGroupQuery = new QueryExpression("xrm_borrowercustomnn")
            {
                ColumnSet = new ColumnSet(lookupFieldName),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId),
                        new ConditionExpression("xrm_borrower", ConditionOperator.Equal, borrowerRef.Id)
                    }
                }
            };

            EntityCollection borrowerGroups = service.RetrieveMultiple(borrowerGroupQuery);
            tracing.Trace("Found {0} Borrower & Group records for group {1} and borrower {2}.",
                borrowerGroups.Entities.Count, groupId, borrowerRef.Id);

            foreach (var borrower in borrowerGroups.Entities)
            {
                Entity updateBorrower = new Entity("xrm_borrowercustomnn", borrower.Id);
                updateBorrower[lookupFieldName] = lookupValue;
                service.Update(updateBorrower);
                tracing.Trace("Updated Borrower & Group {0}: {1} = {2}", borrower.Id, lookupFieldName,
                    lookupValue != null ? lookupValue.Id.ToString() : "null");
            }
        }

        private void HandleOtherEntities(IOrganizationService service, IPluginExecutionContext context, ITracingService tracing, string borrowerStatusField)
        {
            EntityReference oldGroupRef = null;
            EntityReference newGroupRef = null;

            if (context.MessageName.Equals("Create", StringComparison.OrdinalIgnoreCase))
            {
                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity)
                {
                    newGroupRef = entity.GetAttributeValue<EntityReference>("xrm_group");
                }
            }
            else if (context.MessageName.Equals("Update", StringComparison.OrdinalIgnoreCase))
            {
                if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity)
                {
                    if (entity.Contains("xrm_group"))
                        newGroupRef = entity.GetAttributeValue<EntityReference>("xrm_group");

                    if (context.PreEntityImages.Contains("PreImage"))
                    {
                        var preImage = (Entity)context.PreEntityImages["PreImage"];
                        oldGroupRef = preImage.GetAttributeValue<EntityReference>("xrm_group");
                        if (newGroupRef == null)
                            newGroupRef = oldGroupRef;
                    }
                }
            }
            else if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
            {
                if (context.PreEntityImages.Contains("PreImage"))
                {
                    var preImage = (Entity)context.PreEntityImages["PreImage"];
                    oldGroupRef = preImage.GetAttributeValue<EntityReference>("xrm_group");
                }
            }

            string entityName = context.PrimaryEntityName;

            if (oldGroupRef != null && newGroupRef != null && oldGroupRef.Id != newGroupRef.Id)
            {
                int oldCount = CountChildRecords(service, entityName, oldGroupRef.Id);
                UpdateBorrowerStatus(service, borrowerStatusField, oldGroupRef.Id, oldCount > 0, tracing);
            }
            else if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase) && oldGroupRef != null)
            {
                int oldCount = CountChildRecords(service, entityName, oldGroupRef.Id);
                UpdateBorrowerStatus(service, borrowerStatusField, oldGroupRef.Id, oldCount > 0, tracing);
            }

            if (newGroupRef != null && !context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
            {
                int newCount = CountChildRecords(service, entityName, newGroupRef.Id);
                UpdateBorrowerStatus(service, borrowerStatusField, newGroupRef.Id, newCount > 0, tracing);
            }
        }

        private int CountChildRecords(IOrganizationService service, string entityName, Guid groupId)
        {
            QueryExpression query = new QueryExpression(entityName)
            {
                ColumnSet = new ColumnSet(false),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId)
                    }
                }
            };
            return service.RetrieveMultiple(query).Entities.Count;
        }

        private void UpdateBorrowerStatus(IOrganizationService service, string borrowerStatusField, Guid groupId, bool value, ITracingService tracing)
        {
            QueryExpression borrowerGroupQuery = new QueryExpression("xrm_borrowercustomnn")
            {
                ColumnSet = new ColumnSet(borrowerStatusField),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupId)
                    }
                }
            };

            EntityCollection borrowerGroups = service.RetrieveMultiple(borrowerGroupQuery);
            tracing.Trace("Found {0} Borrower & Group records for group {1}.", borrowerGroups.Entities.Count, groupId);

            foreach (var borrower in borrowerGroups.Entities)
            {
                Entity updateBorrower = new Entity("xrm_borrowercustomnn", borrower.Id);
                updateBorrower[borrowerStatusField] = value;
                service.Update(updateBorrower);
                tracing.Trace("Updated Borrower & Group {0}, set {1} = {2}", borrower.Id, borrowerStatusField, value);
            }
        }

        private void HandleExecutedDocuments(IOrganizationService service, IPluginExecutionContext context, ITracingService tracing)
        {
            Entity entity = null;
            Entity preImage = null;
            EntityReference groupRef = null;

            if (context.MessageName.Equals("Create", StringComparison.OrdinalIgnoreCase))
            {
                entity = (Entity)context.InputParameters["Target"];
                groupRef = entity.GetAttributeValue<EntityReference>("xrm_group");
            }
            else if (context.MessageName.Equals("Update", StringComparison.OrdinalIgnoreCase))
            {
                entity = (Entity)context.InputParameters["Target"];
                if (entity.Contains("xrm_group"))
                    groupRef = entity.GetAttributeValue<EntityReference>("xrm_group");
                if (context.PreEntityImages.Contains("PreImage"))
                {
                    preImage = (Entity)context.PreEntityImages["PreImage"];
                    if (groupRef == null) groupRef = preImage.GetAttributeValue<EntityReference>("xrm_group");
                }
            }
            else if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
            {
                if (context.PreEntityImages.Contains("PreImage"))
                {
                    preImage = (Entity)context.PreEntityImages["PreImage"];
                    groupRef = preImage.GetAttributeValue<EntityReference>("xrm_group");
                }
            }

            if (groupRef == null) return;

            tracing.Trace("Handling executed documents for group {0}", groupRef.Id);

            Dictionary<int, string> docTypeToField = new Dictionary<int, string>
            {
                { 971870000, "xrm_cod" },
                { 971870001, "xrm_poa" },
                { 971870002, "xrm_pledgeagreement" },
                { 971870003, "xrm_waiver" },
                { 971870004, "xrm_cancellation" },
                { 971870008, "xrm_commitmentletter" },
                { 971870006, "xrm_aor" },
                { 971870007, "xrm_poar" }
            };

            foreach (var kvp in docTypeToField)
            {
                int docTypeValue = kvp.Key;
                string borrowerField = kvp.Value;

                QueryExpression q = new QueryExpression("xrm_executeddocument")
                {
                    ColumnSet = new ColumnSet("xrm_executeddocumentid"),
                    Criteria = new FilterExpression
                    {
                        Conditions =
                        {
                            new ConditionExpression("xrm_group", ConditionOperator.Equal, groupRef.Id),
                            new ConditionExpression("xrm_documenttype", ConditionOperator.Equal, docTypeValue)
                        }
                    }
                };

                int count = service.RetrieveMultiple(q).Entities.Count;
                bool hasDoc = count > 0;

                tracing.Trace("DocType {0} ({1}): count {2} => setting {3} = {4}",
                    docTypeValue, borrowerField, count, borrowerField, hasDoc);

                QueryExpression borrowerGroupQuery = new QueryExpression("xrm_borrowercustomnn")
                {
                    ColumnSet = new ColumnSet(borrowerField),
                    Criteria = new FilterExpression
                    {
                        Conditions =
                        {
                            new ConditionExpression("xrm_group", ConditionOperator.Equal, groupRef.Id)
                        }
                    }
                };

                EntityCollection borrowerGroups = service.RetrieveMultiple(borrowerGroupQuery);
                foreach (var borrower in borrowerGroups.Entities)
                {
                    Entity updateBorrower = new Entity("xrm_borrowercustomnn", borrower.Id);
                    updateBorrower[borrowerField] = hasDoc;
                    service.Update(updateBorrower);
                    tracing.Trace("Updated Borrower & Group {0}: {1} = {2}", borrower.Id, borrowerField, hasDoc);
                }
            }
        }

        private void HandlePosaExpiry(IOrganizationService service, IPluginExecutionContext context, ITracingService tracing)
        {
            Entity entity = null;
            Entity preImage = null;
            EntityReference groupRef = null;

            if (context.MessageName.Equals("Create", StringComparison.OrdinalIgnoreCase))
            {
                entity = context.InputParameters["Target"] as Entity;
                groupRef = entity?.GetAttributeValue<EntityReference>("xrm_group");
            }
            else if (context.MessageName.Equals("Update", StringComparison.OrdinalIgnoreCase))
            {
                entity = context.InputParameters["Target"] as Entity;
                if (entity?.Contains("xrm_group") == true)
                    groupRef = entity.GetAttributeValue<EntityReference>("xrm_group");

                if (context.PreEntityImages.Contains("PreImage"))
                {
                    preImage = context.PreEntityImages["PreImage"] as Entity;
                    if (groupRef == null)
                        groupRef = preImage?.GetAttributeValue<EntityReference>("xrm_group");
                }
            }
            else if (context.MessageName.Equals("Delete", StringComparison.OrdinalIgnoreCase))
            {
                if (context.PreEntityImages.Contains("PreImage"))
                {
                    preImage = context.PreEntityImages["PreImage"] as Entity;
                    groupRef = preImage?.GetAttributeValue<EntityReference>("xrm_group");
                }
            }

            if (groupRef == null) return;

            tracing.Trace($"Calculating POSA/Extension expiry for group {groupRef.Id}");

            List<DateTime> allDates = new List<DateTime>();
            DateTime todayUtc = DateTime.UtcNow.Date;

            QueryExpression posaQuery = new QueryExpression("xrm_rtlposaschedule")
            {
                ColumnSet = new ColumnSet("xrm_posaexpiry", "xrm_rdpartyposaexpiry"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupRef.Id)
                    }
                }
            };

            foreach (var r in service.RetrieveMultiple(posaQuery).Entities)
            {
                DateTime? posaExpiry = r.GetAttributeValue<DateTime?>("xrm_posaexpiry");
                DateTime? rdPartyExpiry = r.GetAttributeValue<DateTime?>("xrm_rdpartyposaexpiry");

                if (posaExpiry.HasValue)
                {
                    DateTime candidateUtc = DateTime.SpecifyKind(posaExpiry.Value.Date, DateTimeKind.Utc);
                    allDates.Add(candidateUtc);
                    tracing.Trace($"Found POSA expiry (UTC): {candidateUtc:yyyy-MM-dd}");
                }

                if (rdPartyExpiry.HasValue)
                {
                    DateTime candidateUtc = DateTime.SpecifyKind(rdPartyExpiry.Value.Date, DateTimeKind.Utc);
                    allDates.Add(candidateUtc);
                    tracing.Trace($"Found RD Party POSA expiry (UTC): {candidateUtc:yyyy-MM-dd}");
                }
            }

            QueryExpression extQuery = new QueryExpression("xrm_posaextension")
            {
                ColumnSet = new ColumnSet("xrm_newexpirydate"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupRef.Id)
                    }
                }
            };

            foreach (var e in service.RetrieveMultiple(extQuery).Entities)
            {
                DateTime? expiry = e.GetAttributeValue<DateTime?>("xrm_newexpirydate");
                if (!expiry.HasValue) continue;

                DateTime rawUtc = expiry.Value;
                DateTime candidateDate = rawUtc.Date;

                if (rawUtc.TimeOfDay.TotalHours >= 18)
                {
                    candidateDate = candidateDate.AddDays(1);
                }

                allDates.Add(candidateDate);
                tracing.Trace($"Final adjusted POSA extension expiry date: {candidateDate:yyyy-MM-dd}");
            }

            tracing.Trace($"Found {allDates.Count} expiry dates total for group {groupRef.Id}");

            DateTime? closest = null;
            if (allDates.Any(d => d >= todayUtc))
                closest = allDates.Where(d => d >= todayUtc).Min();
            else if (allDates.Count > 0)
                closest = allDates.Where(d => d < todayUtc).Max();

            QueryExpression borrowerGroupQuery = new QueryExpression("xrm_borrowercustomnn")
            {
                ColumnSet = new ColumnSet("xrm_closestdateofexpiryposaposaextension"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("xrm_group", ConditionOperator.Equal, groupRef.Id)
                    }
                }
            };

            var borrowerGroups = service.RetrieveMultiple(borrowerGroupQuery);
            foreach (var borrower in borrowerGroups.Entities)
            {
                Entity update = new Entity("xrm_borrowercustomnn", borrower.Id);
                update["xrm_closestdateofexpiryposaposaextension"] = closest.HasValue
                    ? DateTime.SpecifyKind(closest.Value, DateTimeKind.Utc)
                    : (DateTime?)null;

                service.Update(update);
                tracing.Trace($"Updated Borrower & Group {borrower.Id} → closest expiry = {(closest.HasValue ? closest.Value.ToString("yyyy-MM-dd") : "null")}");
            }
        }
    }
}