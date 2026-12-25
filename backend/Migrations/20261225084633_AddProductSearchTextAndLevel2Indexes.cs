using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FoodDelivery.Migrations
{
    /// <inheritdoc />
    public partial class AddProductSearchTextAndLevel2Indexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "Products",
                type: "character varying(1200)",
                maxLength: 1200,
                nullable: false,
                defaultValue: "");

            if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
            {
                migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
                migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS unaccent;");

                migrationBuilder.Sql("""
                    UPDATE "Products" AS p
                    SET "SearchText" = left(
                        trim(
                            regexp_replace(
                                regexp_replace(
                                    replace(
                                        replace(
                                            lower(unaccent(concat_ws(' ', p."Name", c."Name", r."Name", p."Description"))),
                                            'đ',
                                            'd'
                                        ),
                                        'Đ',
                                        'd'
                                    ),
                                    '[^a-z0-9]+',
                                    ' ',
                                    'g'
                                ),
                                '\s+',
                                ' ',
                                'g'
                            )
                        ),
                        1200
                    )
                    FROM "Categories" AS c, "Restaurants" AS r
                    WHERE p."CategoryId" = c."Id"
                      AND p."RestaurantId" = r."Id";
                    """);

                migrationBuilder.Sql("""
                    CREATE INDEX IF NOT EXISTS "IX_Products_SearchText_Trgm"
                    ON "Products" USING gin ("SearchText" gin_trgm_ops);
                    """);

                migrationBuilder.Sql("""
                    CREATE INDEX IF NOT EXISTS "IX_Products_SearchText_Fts"
                    ON "Products" USING gin (to_tsvector('simple', "SearchText"));
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            if (ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL")
            {
                migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_Products_SearchText_Fts";""");
                migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_Products_SearchText_Trgm";""");
            }

            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "Products");
        }
    }
}
