using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ofa.Infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddCommercialParityAllTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AdditionalLedgersJson",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "AgentId",
                table: "SalesQuotations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AreaId",
                table: "SalesQuotations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingName",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "CoolieAmount",
                table: "SalesQuotations",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "CostCentreId",
                table: "SalesQuotations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerPhone",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "FreightAmount",
                table: "SalesQuotations",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OtherCharges",
                table: "SalesQuotations",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMode",
                table: "SalesQuotations",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PaymentTerms",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PriceTier",
                table: "SalesQuotations",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ReferenceNumber",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "RouteId",
                table: "SalesQuotations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SalesmanId",
                table: "SalesQuotations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShippingAddress",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingGstin",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingName",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingStateCode",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "SupplyType",
                table: "SalesQuotations",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TaxMode",
                table: "SalesQuotations",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TransportMode",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "TransporterId",
                table: "SalesQuotations",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VehicleNumber",
                table: "SalesQuotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "AdditionalLedgersJson",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "AgentId",
                table: "SalesOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AreaId",
                table: "SalesOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingAddress",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "BillingName",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "CoolieAmount",
                table: "SalesOrders",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "CostCentreId",
                table: "SalesOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerPhone",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "SalesOrders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FreightAmount",
                table: "SalesOrders",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OtherCharges",
                table: "SalesOrders",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PaymentMode",
                table: "SalesOrders",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PaymentTerms",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PriceTier",
                table: "SalesOrders",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ReferenceNumber",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "RoundOff",
                table: "SalesOrders",
                type: "decimal(65,30)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "RouteId",
                table: "SalesOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SalesmanId",
                table: "SalesOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShippingAddress",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingGstin",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingName",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingStateCode",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "SupplyType",
                table: "SalesOrders",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TaxMode",
                table: "SalesOrders",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TransportMode",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "TransporterId",
                table: "SalesOrders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VehicleNumber",
                table: "SalesOrders",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "AreaId",
                table: "PurchaseInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CostCentreId",
                table: "PurchaseInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DeliveryDate",
                table: "PurchaseInvoices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EWayBillDate",
                table: "PurchaseInvoices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EWayBillNumber",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PaymentTerms",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ReferenceNumber",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "RouteId",
                table: "PurchaseInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SalesmanId",
                table: "PurchaseInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShippingAddress",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingGstin",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingName",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ShippingStateCode",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TaxMode",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: false)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TransportMode",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "TransporterId",
                table: "PurchaseInvoices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VehicleNumber",
                table: "PurchaseInvoices",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AdditionalLedgersJson",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "AgentId",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "BillingName",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "CoolieAmount",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "CostCentreId",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "CustomerPhone",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "FreightAmount",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "OtherCharges",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "PaymentMode",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "PaymentTerms",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "PriceTier",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "RouteId",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "SalesmanId",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "ShippingAddress",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "ShippingGstin",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "ShippingName",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "ShippingStateCode",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "SupplyType",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "TaxMode",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "TransportMode",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "TransporterId",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "VehicleNumber",
                table: "SalesQuotations");

            migrationBuilder.DropColumn(
                name: "AdditionalLedgersJson",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "AgentId",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "BillingAddress",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "BillingName",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "CoolieAmount",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "CostCentreId",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "CustomerPhone",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "FreightAmount",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "OtherCharges",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "PaymentMode",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "PaymentTerms",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "PriceTier",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "RoundOff",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "RouteId",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "SalesmanId",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "ShippingAddress",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "ShippingGstin",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "ShippingName",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "ShippingStateCode",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "SupplyType",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "TaxMode",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "TransportMode",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "TransporterId",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "VehicleNumber",
                table: "SalesOrders");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "CostCentreId",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "DeliveryDate",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "EWayBillDate",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "EWayBillNumber",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "PaymentTerms",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "RouteId",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "SalesmanId",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ShippingAddress",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ShippingGstin",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ShippingName",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "ShippingStateCode",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "TaxMode",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "TransportMode",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "TransporterId",
                table: "PurchaseInvoices");

            migrationBuilder.DropColumn(
                name: "VehicleNumber",
                table: "PurchaseInvoices");
        }
    }
}
