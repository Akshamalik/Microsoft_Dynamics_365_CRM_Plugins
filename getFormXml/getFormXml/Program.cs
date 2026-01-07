using System;
using System.Collections.Generic;
using Microsoft.Xrm.Tooling.Connector;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using Microsoft.Xrm.Sdk.Messages;

namespace CrmContactMigration
{
    internal class Program
    {
        //maps the contact from source to destination
        static Dictionary<Guid, Guid> contactMap = new Dictionary<Guid, Guid>();
        //mapss the account from source to destination
        static Dictionary<Guid, Guid> accountMap = new Dictionary<Guid, Guid>();

        //holds pending primarycontact links
        static List<(Guid sourceContactId, Guid sourceParentContactId)> pendingContactParentLinks =
            new List<(Guid, Guid)>();

        static void Main(string[] args)
        {
            try
            {
                // Source Environment Connection
                // Source Environment Connection
var sourceConnectionString = Environment.GetEnvironmentVariable("SOURCE_CRM_CONNECTION");
                CrmServiceClient sourceConn = new CrmServiceClient(sourceConnectionString);
                IOrganizationService sourceService = GetService(sourceConn);
                if (sourceService == null) { Console.WriteLine("❌ Failed to connect SOURCE"); return; }
                Console.WriteLine("✅ Connected to SOURCE CRM!");

                // Destination Environment Connection
                var destinationConnectionString = Environment.GetEnvironmentVariable("DEST_CRM_CONNECTION");

                CrmServiceClient destinationConn = new CrmServiceClient(destinationConnectionString);
                IOrganizationService destinationService = GetService(destinationConn);
                if (destinationService == null) { Console.WriteLine("❌ Failed to connect DESTINATION"); return; }
                Console.WriteLine("✅ Connected to DESTINATION CRM!");
                // Fetch all contacts from source
                var sourceContacts = FetchAllContacts(sourceService);
                foreach (var sourceContact in sourceContacts)
                {
                    // Check by GUID only in destination
                    Entity existing = GetContactById(destinationService, sourceContact.Id);

                    if (existing == null)
                    {
                        Console.WriteLine($"\n➡️ Migrating Contact (source GUID): {sourceContact.Id}");
                        Guid destContactId = UpsertContact(destinationService, sourceContact, sourceService);

                        if (destContactId != Guid.Empty)
                        {
                            // store mapping (source -> dest)
                            contactMap[sourceContact.Id] = destContactId;

                            // Migrate Cases: query by sourceContact.Id but link to destContactId
                            MigrateCases(sourceService, destinationService, sourceContact.Id, destContactId);
                        }
                        else
                        {
                            Console.WriteLine($"   ⚠️ Upsert returned empty id for contact {sourceContact.Id} — skipping related migration.");
                        }
                    }
                    else
                    {
                        Console.WriteLine($"✔️ Already Exists (GUID): {sourceContact.Id}");
                        // even if it exists, store mapping so we can use it
                        contactMap[sourceContact.Id] = existing.Id;
                    }
                }
                if (pendingContactParentLinks.Count > 0)
                {
                    Console.WriteLine("\n🔁 Resolving pending parent-contact links...");
                    foreach (var (sourceChildId, sourceParentId) in pendingContactParentLinks)
                    {
                        if (!contactMap.ContainsKey(sourceChildId))
                        {
                            Console.WriteLine($"   ⚠️ child contact {sourceChildId} not found in contactMap, skipping");
                            continue;
                        }
                        if (!contactMap.ContainsKey(sourceParentId))
                        {
                            Console.WriteLine($"   ⚠️ parent contact {sourceParentId} not migrated / not found in map, skipping");
                            continue;
                        }

                        Guid destChildId = contactMap[sourceChildId];
                        Guid destParentId = contactMap[sourceParentId];

                        // update the child contact in destination to set parentcustomerid => contact/destParentId
                        try
                        {
                            Entity childToUpdate = new Entity("contact", destChildId);
                            childToUpdate["parentcustomerid"] = new EntityReference("contact", destParentId);
                            destinationService.Update(childToUpdate);
                            Console.WriteLine($"   ✅ Set parentcontact {destParentId} on contact {destChildId}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"   ⚠️ Failed to set parent contact for {destChildId}: {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error" + ex.Message);
            }

            Console.WriteLine("\nDone. Press any key to exit...");
            Console.ReadKey();
        }

        // -------------------------
        // Helper: extract service
        // -------------------------
        static IOrganizationService GetService(CrmServiceClient conn)
        {
            if (conn.OrganizationWebProxyClient != null)
                return (IOrganizationService)conn.OrganizationWebProxyClient;
            else
                return (IOrganizationService)conn.OrganizationServiceProxy;
        }

        //Fetches all contacts from source
        static List<Entity> FetchAllContacts(IOrganizationService service)
        {
            List<Entity> allContacts = new List<Entity>();
            QueryExpression query = new QueryExpression("contact")
            {
                ColumnSet = new ColumnSet("fullname", "firstname", "lastname", "emailaddress1", "telephone1", "parentcustomerid"),
                PageInfo = new PagingInfo { Count = 5000, PageNumber = 1 }
            };

            while (true)
            {
                EntityCollection results = service.RetrieveMultiple(query);
                allContacts.AddRange(results.Entities);

                if (results.MoreRecords)
                {
                    query.PageInfo.PageNumber++;
                    query.PageInfo.PagingCookie = results.PagingCookie;
                }
                else break;
            }

            return allContacts;
        }

        //Gets all contacts by ids from destination
        static Entity GetContactById(IOrganizationService service, Guid contactId)
        {
            try
            {
                Entity existing = service.Retrieve("contact", contactId, new ColumnSet("contactid"));
                return existing;
            }
            catch
            {
                return null; // Not found
            }
        }

        static Guid UpsertContact(IOrganizationService destinationService, Entity sourceContact, IOrganizationService sourceService)
        {
            // Prepare the contact to upsert in destination
            Entity newContact = new Entity("contact")
            {
                Id = sourceContact.Id // try to preserve GUID
            };

            if (sourceContact.Contains("fullname")) newContact["fullname"] = sourceContact["fullname"];
            if (sourceContact.Contains("firstname")) newContact["firstname"] = sourceContact["firstname"];
            if (sourceContact.Contains("lastname")) newContact["lastname"] = sourceContact["lastname"];
            if (sourceContact.Contains("emailaddress1")) newContact["emailaddress1"] = sourceContact["emailaddress1"];
            if (sourceContact.Contains("telephone1")) newContact["telephone1"] = sourceContact["telephone1"];

            Guid destAccountId = Guid.Empty;
            EntityReference parentRef = null;

            // If source has a parentcustomerid, resolve/create the account (but DO NOT set primarycontact yet)
            if (sourceContact.Contains("parentcustomerid"))
            {
                parentRef = sourceContact.GetAttributeValue<EntityReference>("parentcustomerid");
                Console.WriteLine($"   🔎 Contact has parent ref: {parentRef?.Id} ({parentRef?.LogicalName})");

                if (parentRef != null)
                {
                    if (parentRef.LogicalName == "account")
                    {
                        // Retrieve account info from source
                        Entity sourceAccount = sourceService.Retrieve("account", parentRef.Id, new ColumnSet("name"));

                        // Ensure account exists in destination (create/find), but DO NOT set primarycontact here
                        destAccountId = EnsureAccountCreateOnly(destinationService, sourceAccount, parentRef.Id);
                        // link contact's parentcustomerid to the destination account
                        newContact["parentcustomerid"] = new EntityReference("account", destAccountId);
                    }
                    else if (parentRef.LogicalName == "contact")
                    {
                        // parent is another contact: attempt to map parent contact via contactMap
                        Guid sourceParentId = parentRef.Id;
                        if (contactMap.ContainsKey(sourceParentId))
                        {
                            Guid destParentId = contactMap[sourceParentId];
                            newContact["parentcustomerid"] = new EntityReference("contact", destParentId);
                        }
                        else
                        {
                            // parent contact not yet migrated — add to pending list to resolve in second pass
                            pendingContactParentLinks.Add((sourceContact.Id, parentRef.Id));
                            Console.WriteLine($"   ⚠️ Parent contact {parentRef.Id} not migrated yet — will resolve later.");
                        }
                    }
                }
            }

            // Upsert the contact now (so it exists in destination)
            try
            {
                var req = new UpsertRequest { Target = newContact };
                var resp = (UpsertResponse)destinationService.Execute(req);

                // We tried to preserve GUID by setting newContact.Id; dest id should be that GUID in most cases
                Guid destContactId = newContact.Id;

                // store mapping (source -> dest) (important for linking related records)
                contactMap[sourceContact.Id] = destContactId;

                Console.WriteLine(resp.RecordCreated
                    ? $"✅ Contact Created: {newContact.GetAttributeValue<string>("fullname")} (dest: {destContactId})"
                    : $"🔄 Contact Updated: {newContact.GetAttributeValue<string>("fullname")} (dest: {destContactId})");

                // Now that the contact exists in destination, we can safely set Account.primarycontactid if needed
                if (destAccountId != Guid.Empty)
                {
                    SetAccountPrimaryIfEmpty(destinationService, destAccountId, destContactId);
                }

                return destContactId;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Failed to upsert contact {sourceContact.Id}: {ex.Message}");
                return Guid.Empty;
            }
        }
        static Guid EnsureAccountCreateOnly(IOrganizationService destinationService, Entity sourceAccount, Guid sourceAccountId)
        {
            // If we've already resolved this source account, return it
            if (accountMap.ContainsKey(sourceAccountId))
                return accountMap[sourceAccountId];

            string accountName = sourceAccount.GetAttributeValue<string>("name");
            if (string.IsNullOrWhiteSpace(accountName))
                throw new Exception("⚠️ Account name is missing in source.");

            // Try to find account in destination by name
            QueryExpression query = new QueryExpression("account")
            {
                ColumnSet = new ColumnSet("accountid"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("name", ConditionOperator.Equal, accountName)
                    }
                }
            };

            EntityCollection results = destinationService.RetrieveMultiple(query);

            Guid destAccountId;
            if (results.Entities.Count > 0)
            {
                destAccountId = results.Entities[0].Id;
                Console.WriteLine($"   ✔️ Account already exists in destination: {accountName} (dest: {destAccountId})");
            }
            else
            {
                // Create account in destination (do NOT set primarycontactid yet)
                Entity newAccount = new Entity("account")
                {
                    ["name"] = accountName
                };

                destAccountId = destinationService.Create(newAccount);
                Console.WriteLine($"   ➕ Account created in destination: {accountName} (dest: {destAccountId})");
            }

            // cache mapping: sourceAccountId -> destAccountId
            accountMap[sourceAccountId] = destAccountId;
            return destAccountId;
        }

        static void SetAccountPrimaryIfEmpty(IOrganizationService destinationService, Guid destAccountId, Guid destContactId)
        {
            try
            {
                Entity account = destinationService.Retrieve("account", destAccountId, new ColumnSet("primarycontactid"));
                bool hasPrimary = account.Contains("primarycontactid") && account["primarycontactid"] != null;

                if (!hasPrimary)
                {
                    account["primarycontactid"] = new EntityReference("contact", destContactId);
                    destinationService.Update(account);
                    Console.WriteLine($"   🔗 Primary Contact set for account {destAccountId} -> contact {destContactId}");
                }
                else
                {
                    Console.WriteLine($"   ℹ️ Account {destAccountId} already has primary contact, skipping.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"   ⚠️ Failed to set primary contact on account {destAccountId}: {ex.Message}");
            }
        }
        static void MigrateCases(IOrganizationService sourceService, IOrganizationService destinationService, Guid sourceContactId, Guid destContactId)
        {
            QueryExpression query = new QueryExpression("incident")
            {
                ColumnSet = new ColumnSet("title", "description", "caseorigincode", "prioritycode", "statuscode", "customerid"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("customerid", ConditionOperator.Equal, sourceContactId)
                    }
                }
            };

            var cases = sourceService.RetrieveMultiple(query);

            foreach (var sourceCase in cases.Entities)
            {
                Entity newCase = new Entity("incident");
                foreach (var attr in sourceCase.Attributes)
                {
                    if (attr.Key != "incidentid" && attr.Key != "customerid")
                    {
                        newCase[attr.Key] = attr.Value;
                    }
                }

                // Link to the migrated contact in destination
                newCase["customerid"] = new EntityReference("contact", destContactId);

                try
                {
                    destinationService.Create(newCase);
                    Console.WriteLine($"   ➕ Case migrated: {newCase.GetAttributeValue<string>("title")}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   ⚠️ Failed migrating Case: {ex.Message}");
                }
            }
        }
    }
}
