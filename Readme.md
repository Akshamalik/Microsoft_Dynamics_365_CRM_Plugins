# Microsoft Dynamics 365 CRM Plugins (C#)

This repository contains a collection of Microsoft Dynamics 365 / Dataverse plugins developed using C# and the XRM SDK.
Each plugin focuses on implementing specific business logic, validations, and automation inside Dynamics 365 CRM.

The goal of this repository is to demonstrate server-side CRM development skills, including entity operations, field updates, calculations, and real-world business scenarios implemented through plugins.

# 📌 Overview

These plugins are designed to run in Microsoft Dynamics 365 (Online / On-Premise) and execute on various pipeline stages such as:
Pre-Operation
Post-Operation
Create / Update / Delete messages

They handle tasks like:
Updating calculated fields
Maintaining data consistency
Automating business rules
Improving CRM process efficiency

# 🛠 Tech Stack Used

C# (.NET Framework)
Microsoft.Xrm.Sdk
Microsoft.Xrm.Sdk.Query
Dynamics 365 / Dataverse
Plugin Registration Tool
Visual Studio

# 📂 Plugin Functionalities

Below is a summary of the different CRM functionalities implemented in this repository:

🔹 Change Field Values Plugin

Updates specific CRM fields automatically when a record is created or updated.

Functionality Includes:
Reading input parameters from the execution context
Modifying field values based on business rules
Preventing unnecessary updates using context checks
Using tracing service for debugging

🔹 Update Total Fees Plugin

Automatically calculates and updates Total Fees based on related fields such as:
Fee components
Loan amounts
Duration or other dependent values

Key Highlights:
Field-based calculations
Ensures accurate financial data
Executes during Update/Create operations
Prevents recursive plugin execution

🔹 Loan Calculation Plugin

Handles loan-related computations such as:
Loan amount updates
EMI or derived values
Conditional logic based on loan status

Key Highlights:
Uses IPluginExecutionContext
Fetches entity data using QueryExpression
Updates related CRM records
Business-rule-driven calculations

🔹 Update Account / Borrower Information

Automatically synchronizes and updates borrower or account-related data.

Key Highlights:
Maintains data consistency across entities
Updates lookup and text fields
Triggered on related entity changes
Improves data accuracy in CRM

🔹 Timeline / Activity Copy Plugin

Copies or creates activities (tasks, notes, timeline records) between entities.

Key Highlights:
Activity entity handling
Record cloning logic
Reduces manual data entry
Useful for follow-ups and process automation

🔹 Validation & Business Rule Enforcement

Implements server-side validations to ensure:
Mandatory fields are filled
Invalid data is blocked
Business rules are enforced consistently
Key Highlights:
Uses InvalidPluginExecutionException
Runs in Pre-Operation stage
Prevents incorrect CRM data entry

🔍 CRM Concepts Used

IPlugin
IPluginExecutionContext
ITracingService
IOrganizationService
Entity and EntityReference
QueryExpression
Pre & Post Images
Plugin Depth checks
Secure & Unsecure Configuration

# 🚀 How to Use These Plugins

Clone the repository:
git clone <your-repository-url>


Open the solution in Visual Studio
Restore NuGet packages (if required)
Build the project
Register the plugin using:
Plugin Registration Tool

XrmToolBox
Configure:
Message (Create / Update)
Primary Entity
Pipeline Stage
Execution Mode (Sync / Async)

# 🎯 Purpose of This Repository

Practice Dynamics 365 Plugin Development
Implement real-world CRM business logic
Understand Dataverse event pipeline
Showcase CRM backend development skills
Serve as a reference for future CRM projects

# ✨ Author

Created with ❤️ by Aksha
Microsoft Dynamics 365 Funtional Consultant | CRM | C# Plugin Developer