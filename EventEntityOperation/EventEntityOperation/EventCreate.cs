using System;
using System.Collections.Generic;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace EventEntityOperation
{
    public class EventCreate : IPlugin
    {
        ITracingService tracingService;
        IPluginExecutionContext context;
        IOrganizationServiceFactory serviceFactory;
        IOrganizationService service;
        string message;
        string plugin= "EventCreate";
        Entity preImage;
        bool isDateOrLocationChanged;

        public void Execute(IServiceProvider serviceProvider)
        {
            tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            //fetch and validate context
            context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (!IsValid(context)) return;
            serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            service = serviceFactory.CreateOrganizationService(context.UserId);

            if (!(context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity)) return;
            //validate entity
            if (!IsValid(entity)) return;

            if (entity.LogicalName != "appointment") return;

            message = context.MessageName.ToLower();

            try
            {
                switch (message)
                {
                    case "create":
                        SendEmailToAttendees(entity, "New Meeting Scheduled", "A new meeting has been scheduled. Please check your calendar.");
                        break;
                    case "update":
                        preImage = context.PreEntityImages.Contains("PreImage") ? (Entity)context.PreEntityImages["PreImage"] : null;
                        if (!IsValid(preImage)) return;
                        isDateOrLocationChanged = false;
                        HandleUpdateEvent(entity,preImage,isDateOrLocationChanged);
                        break;
                }
            }
            catch (Exception ex)
            {
                tracingService.Trace($"Error: {ex.Message} - {ex.StackTrace}");
                throw new InvalidPluginExecutionException($"An error occurred in plugin: {plugin} {ex.Message}");
            }
        }

        // Helper method to handle update event
        private void HandleUpdateEvent(Entity entity,Entity preImage, bool isDateOrLocationChanged)
        {
            if (preImage != null)
            {
                if ((entity.Contains("scheduledstart") && preImage.Contains("scheduledstart") && entity["scheduledstart"].ToString() != preImage["scheduledstart"].ToString()) ||
                    (entity.Contains("location") && preImage.Contains("location") && entity["location"].ToString() != preImage["location"].ToString()))
                {
                    isDateOrLocationChanged = true;
                }
            }

            if (isDateOrLocationChanged)
            {
                SendEmailToAttendees(preImage, "Updated Meeting Information", "The meeting's date and/or location has been updated. Please check the details.");
            }

            SendEmailToNewAttendees(preImage, entity);
        }

        // Helper method to send email to attendees
        private void SendEmailToAttendees(Entity entity, string subject, string description)
        {
            List<Entity> toPartyList = new List<Entity>();
            EntityCollection attendees = entity.Contains("requiredattendees") ? (EntityCollection)entity["requiredattendees"] : null;
            if(!IsValid(attendees)) return;

            if (attendees == null || attendees.Entities.Count == 0)
            {
                tracingService.Trace("No contact attendees to send email.");
                return;
            }

            foreach (Entity attendee in attendees.Entities)
            {
                if (attendee.Contains("partyid") && attendee["partyid"] is EntityReference partyRef && partyRef.LogicalName == "contact")
                {
                    toPartyList.Add(new Entity("activityparty") { ["partyid"] = new EntityReference("contact", partyRef.Id) });
                }
            }

            if (toPartyList.Count == 0)
            {
                tracingService.Trace("No valid contacts to send email.");
                return;
            }

            Entity email = new Entity("email")
            {
                ["from"] = new Entity[] { new Entity("activityparty") { ["partyid"] = new EntityReference("systemuser", context.UserId) } },
                ["to"] = toPartyList.ToArray(),
                ["subject"] = subject,
                ["description"] = description
            };

            Guid emailId = service.Create(email);
            tracingService.Trace($"Email created with ID: {emailId}");

            service.Execute(new SendEmailRequest { EmailId = emailId, TrackingToken = "", IssueSend = true });
            tracingService.Trace("Email Sent Successfully.");
        }

        private void SendEmailToNewAttendees(Entity preImage, Entity entity)
        {
            EntityCollection previousAttendees = preImage.Contains("requiredattendees") ? (EntityCollection)preImage["requiredattendees"] : new EntityCollection();
            EntityCollection currentAttendees = entity.Contains("requiredattendees") ? (EntityCollection)entity["requiredattendees"] : new EntityCollection();
            List<Entity> newAttendees = new List<Entity>();

            foreach (Entity currentAttendee in currentAttendees.Entities)
            {
                if (currentAttendee.Contains("partyid") && currentAttendee["partyid"] is EntityReference currentPartyRef && currentPartyRef.LogicalName == "contact")
                {
                    bool isNew = true;
                    foreach (Entity prevAttendee in previousAttendees.Entities)
                    {
                        if (prevAttendee.Contains("partyid") && prevAttendee["partyid"] is EntityReference prevPartyRef && currentPartyRef.Id == prevPartyRef.Id)
                        {
                            isNew = false;
                            break;
                        }
                    }
                    if (isNew)
                    {
                        newAttendees.Add(new Entity("activityparty") { ["partyid"] = new EntityReference("contact", currentPartyRef.Id) });
                    }
                }
            }

            if(!IsValid(newAttendees)) return;

            if (newAttendees.Count > 0)
            {
                Entity email = new Entity("email")
                {
                    ["from"] = new Entity[] { new Entity("activityparty") { ["partyid"] = new EntityReference("systemuser", context.UserId) } },
                    ["to"] = newAttendees.ToArray(),
                    ["subject"] = "Welcome to the Meeting",
                    ["description"] = "You have been added to a meeting. Please check the details."
                };

                Guid emailId = service.Create(email);
                tracingService.Trace($"Email created with ID: {emailId}");

                service.Execute(new SendEmailRequest { EmailId = emailId, TrackingToken = "", IssueSend = true });
                tracingService.Trace("Email Sent Successfully to new attendees.");
            }
        }

        // Helper method to check if the attribute is valid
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
