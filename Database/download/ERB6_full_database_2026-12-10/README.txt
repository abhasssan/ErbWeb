ERB6 - full database, latest version (2026-12-10)
Includes every change up to alter_24 (donors).

Run in SQL Server Management Studio, in this order, each once:
  1_ERB6_01_full_database.sql                         creates the ERB6 database, tables and starter data -> SUCCESS
  2_ngo_procurement_alter_15_itt.sql                  ITT
  3_ngo_procurement_alter_20_budget_transactions_accounts.sql   budget transactions report
  4_ngo_procurement_alter_21_direct_payment_vouchers.sql        report view for direct payment vouchers

Each script must end with SUCCESS. Do not run any other alter script after these.
Another database name: replace every "ERB6" in all four files (Replace All) and in the connection string.
Needs SQL Server 2016 SP1 or later.
