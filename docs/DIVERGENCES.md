# DIVERGENCES — что провайдер делает правильно, а порт ещё не умеет

Ориентир — замороженный снимок документации H2 в `../h2sharp/docs/` и эталонный jar
`h2-2.5.259-SNAPSHOT.jar` на JVM. Не текущее состояние порта: порт растёт, и то, чего в нём
пока нет, — его работа, а не свойство H2.

Правило реестра: **провайдер не подстраивается под текущие пробелы порта.** Он генерирует то,
что требует H2 2.5, и записывает расхождение здесь.

**Не работает — значит дефект порта.** Тест, падающий из-за неперенесённой в порт функции,
помечается трейтом `BlockedByPort` и остаётся в наборе: он делает видимым, что порт до сих пор
не догнал H2. Два прогона:

* `dotnet test --filter "Category!=BlockedByPort"` — зелёный: всё, что может пройти, проходит;
* `dotnet test --filter "Category=BlockedByPort"` — перечень дефектов порта.

## Состояние

| Что | Состояние |
|---|---|
| Провайдер собирается | да, против релизного `linq2db 6.5.0`; `LinqToDbProject` переключает на локальную копию |
| Публичный API | `H2SharpTools.GetDataProvider`, `CreateDataConnection`, `H2SharpProvider`, `H2SharpVersion`, `H2SharpOptions`, `H2SharpDataSources` |
| Строка подключения | классический ADO.NET `key=value`; JDBC URL не принимается |
| Генерация SQL | кавычки имён, типы H2, `LIMIT`/`OFFSET` с числом-параметром, конкатенация через `CONCAT` |
| Флаги возможностей | по H2 2.5, а не по текущему порту |
| Схемный провайдер | читает `INFORMATION_SCHEMA` по H2 2.5: таблицы, колонки, ключи, ссылки, подпрограммы |
| Перевод членов | даты (`EXTRACT`, `DATEADD`), математика, строки (`LOCATE`), массивы, битовые операции |
| Набор провайдера | **104 из 104** на `net8.0` и `net10.0`; `BlockedByPort` — 0 |
| Набор `ModelTests` | **180 из 180** на `net8.0` и `net10.0`; `BlockedByPort` — 0 |

Оба набора зелёные целиком, и ни один тест не помечен `BlockedByPort`: формы, которые Tests и
ModelTests спрашивают, порт читает. Это не утверждение, что порт закончен, — это утверждение,
что в проверенном наборе дефектов порта не осталось.

## Что провайдер проверяет на живом движке

| Что | Где проверяется |
|---|---|
| `SELECT`, `WHERE`, `ORDER BY`, `GROUP BY`, `HAVING`, `DISTINCT`, `LIMIT`/`OFFSET` | `ForumQueryTests`, `H2SharpProviderTests` |
| соединения: запятая, `INNER`, `LEFT`, `RIGHT`, `CROSS`, `ON`, `USING` | `ForumSetQueryTests`, `H2SharpProviderTests` |
| подзапросы, `EXISTS`, `IN`, `IN (SELECT …)`, производные таблицы, CTE | `ForumSetQueryTests`, `ForumQueryTests` |
| `UNION`, `UNION ALL`, `INTERSECT`, `EXCEPT` | `ForumSetQueryTests` |
| оконные функции: `ROW_NUMBER`, ранги, `LAG`/`LEAD`, `FIRST_VALUE`, `NTH_VALUE`, `NTILE`, `FILTER (WHERE …)` | `ForumAggregateWindowTests` |
| `INSERT`, `UPDATE`, `DELETE`, identity-ключ через `FINAL TABLE`, последовательности | `ForumUpdateTests`, `ForumSeedTests`, `H2SharpIdentityTests`, `H2SharpSequenceTests` |
| типы H2: `varchar`, `char`, `numeric`, `varbinary`, `uuid`, `json`, `clob`, `blob`, `timestamp`, `time`, `boolean`, целые и вещественные | `ForumTypedColumnTests`, `H2SharpTypeRoundTrip`, `H2SharpTypeTests` |
| произвольная точность (`BigInteger` в `numeric(78,0)`) и беззнаковые значения в широких типах H2 | `H2SharpUpstreamTypeTests` |
| `DateOnly`, `TimeOnly`, `TimeSpan` как `INTERVAL`, точность/масштаб `decimal` по умолчанию | `H2SharpConformanceTests`, `H2SharpTypeTests` |
| `NaN`/`Infinity`, большие `CLOB`/`BLOB`, enum по `[MapValue]`, `BulkCopy` (все три режима), `InsertOrUpdate` через `MERGE` | `H2SharpConformanceTests` |
| выборочные части каталога `GetTables`/`GetProcedures` | `H2SharpSchemaProviderTests` |
| массивы: DDL `integer ARRAY`, литералы, `ARRAY_CONTAINS`, `ARRAY_CAT`, `ARRAY_LENGTH`, `CARDINALITY`, сравнение `=` | `ForumArrayTests`, `H2SharpTypeTests` |
| функции H2: строки, даты, математика, битовые операции, агрегаты, `LISTAGG` с `WITHIN GROUP` | `ForumFunctionTests` |
| `UNNEST` по массиву каждой строки и табличные .NET-функции в `LATERAL` | `H2SharpUnnestTests`, `H2SharpRecordTableFunctionTests` |
| XML как текст: `XMLPARSE` через зарегистрированную .NET-функцию, функции `XMLNODE`/`XMLTEXT` и чтение в `XDocument`/`XmlDocument` | `H2SharpXmlTests` |
| SQL `ROW` в форме, которую отдаёт H2 | `H2SharpRowTypeTests` |
| .NET-агрегат, зарегистрированный через `RegisterAggregate`, рядом со встроенным `AVG` | `H2SharpCustomAggregateTests` |
| `COMMENT ON`, внешние ключи в DDL, `MERGE`, `SYSTEM_RANGE` | `ForumSchemaTests`, `H2SharpProviderTests` |
| каталог: таблицы, колонки, типы, identity, комментарии, первичные и внешние ключи | `ForumSchemaTests`, `H2SharpSchemaProviderTests` |
| память и файл: база, которая живёт дольше соединения (нужна `DataContext`) | `UsageExamplesTests.A_data_context_works_the_same_way` |
| одно владение базой: один `H2DataSource` на строку подключения, память и расширения живут вместе с ним | `H2SharpDataSourceTests` |

## Что осталось

| Что | Почему |
|---|---|
| `CREATE ALIAS` | В H2 2.5 это Java-код, который база хранит и компилирует; порт не хранит исполняемый код (D-037). Функция регистрируется на соединении через `IH2Extensions.RegisterUdf`, а не создаётся SQL-оператором. Тест `A_function_of_java_is_refused_cheerfully` фиксирует отказ с `TODOException`, а не подделывает функцию. |
| `CREATE AGGREGATE` с телом на SQL | В H2 2.5 агрегат — это класс Java, а не SQL-текст. В H2Sharp обычный .NET-агрегат регистрируется через `RegisterAggregate` и вызывается из linq2db; SQL-тело, как у PostgreSQL, не поддерживается. |
| типы, которых у H2 2.5 нет | `jsonb`, `xml` как отдельный тип, диапазоны, составные типы PostgreSQL и `tsvector` — их не переносят, потому что у H2 нет их формы. XML при этом работает как текст: `XMLNODE`/`XMLTEXT` и зарегистрированный `XMLPARSE` дают `XDocument`/`XmlDocument`; `ROW` у H2 есть и читается как набор полей. Беззнаковых целых типов у H2 тоже нет, но значения `ushort`/`uint`/`ulong` помещаются в `integer`/`bigint`/`numeric(20,0)`. |
| массовая загрузка `BinaryCopy` | Это протокол PostgreSQL; у H2 2.5 нет ничего похожего, и в движке нет массовой загрузки. |

## Что было сломано и как починено

| Симптом | Причина | Починка |
|---|---|---|
| `INSERT INTO "Rows" (Id, Name, Price) VALUES (Id, Name, Price)` — значения выходили именами столбцов, и движок отвечал `ExpressionColumn.GetValue: no resolver is set on this expression` | Провайдер не переопределял `Convert`. Базовый `Convert` в linq2db пишет имя **как есть**, потому что префикс параметра — дело каждого провайдера: PostgreSQL пишет `:`, Oracle — `:`, а H2Sharp пишет `$`. Имена столбцов при этом тоже выходили без кавычек, а H2 складывает некавыченное в верхний регистр | `H2SharpSqlBuilder.Convert` переопределён: параметры — `$name`, все идентификаторы — в кавычках; ADO-слой переписывает их в `$N` |
| строка подключения собиралась в URL, которого движок больше не принимает | Провайдер переводил `Data Source=…` в `jdbc:h2:…`; движок перешёл на классический `key=value` и перестал принимать URL | перевод убран: провайдер передаёт строку движку как есть; `H2SharpConnectionString` удалён, тест `The_connection_string_is_the_classic_ado_one` фиксирует обе стороны |
| `"Id" integer not null  NOT NULL` | nullability писалась и в типе, и атрибутом | только атрибут: `"Id" integer NOT NULL` |
| `"Text" varchar` — длина терялась | длина не попадала в тип | `"Text" varchar(50)` |
| `"Money" numeric` — точность терялась | точность и разрядность не попадали в тип | `"Money" numeric(18, 2)` |
| `DataType.DateTime2` создавал `varchar` | тип не был известен схеме отображений | `timestamp` |
| `byte[]` создавал `"Bytes" smallint ARRAY` | массив байт был зарегистрирован как массив чисел | `varbinary` |
| identity-столбец не создавался | в DDL не было identity, и ключу некуда было вернуться | `GENERATED BY DEFAULT AS IDENTITY`, ключ через `FINAL TABLE` |
| `LIMIT` без числа | формат счётчика не подставлял параметр | `LIMIT $p` — число уходит параметром |
| `a \|\| b` | у H2 2.5 есть `CONCAT`, а трубы читает не порт, а эталон | `CONCAT(a, b)` |
| `CHARINDEX(a, b)` | функция SQL Server | `LOCATE(a, b)` — функция H2 2.5 |
| члены даты не переводились | перевода не было | `EXTRACT(YEAR FROM x)`, `DATEADD(DAY, 1, x)` |
| `DayOfWeek` отвечал понедельником на вторник | базовый перевод вычитал единицу после `EXTRACT(DOW)`, наследие PostgreSQL | `EXTRACT(DOW FROM x) % 7` из транслятора провайдера |
| `&`, `\|`, `^`, `<<`, `>>` | инфиксных форм у H2 нет | `BITAND`, `BITOR`, `BITXOR`, `LSHIFT`, `RSHIFT` |
| `new DateTime(y, m, d)` не переводился | у H2 нет `make_date` | `CAST(CONCAT(y, '-', m, '-', d) AS TIMESTAMP)` / `AS DATE` |
| `SequenceEqual` не переводился | `ReadOnlySpan` в дереве ронял построитель | `array1 = array2` |
| `TimeOnly` из `TIME` падал | движок отдаёт `TimeSpan` | `SetConvertExpression<TimeSpan, TimeOnly>` |
| `BINARY` в каталоге был `Undefined` | имя типа не опознавалось | `"BINARY" => DataType.Binary` |
| функции массивов писали третий аргумент с типом элемента | H2 принимает только значения | `IgnoreGenericParameters = true` |
| `decimal` без точности создавал `numeric` с масштабом 0, и `1.5` становилось `2` | H2 `NUMERIC` без объявленного масштаба округляет до целого | `numeric(18,2)` по умолчанию, как у EF-провайдера |
| `InsertOrUpdate` отвечал `query type is not supported` | SQL builder не переопределял `BuildInsertOrUpdateQuery` | `MERGE INTO … USING … ON … WHEN MATCHED/NOT MATCHED` |

Найдено это было **инструментированной локальной копией ядра linq2db**: в `BasicSqlBuilder` печатается
выражение-значение вставки, в `DataProviderBase.InitCommand` — сам SQL и параметры. Обе точки
включаются переменной окружения `LINQ2DB_DEBUG_SQL=1`.

Сборка по умолчанию идёт против релизного пакета `linq2db 6.5.0`. Для отладки её можно
перевести на локальную копию исходников: пакет инструментировать нельзя. Свойство
`LinqToDbProject` указывает путь к проекту linq2db и включает эту сборку.

## Каталог

`GetSchemaProvider()` у linq2db — обязательный член, и его нельзя не реализовать. Каталог H2
(`INFORMATION_SCHEMA`) — единственный каталог, который у H2 2.5 есть, и провайдер читает его так,
как его описывает документация H2 2.5:

| Что читается | Откуда |
|---|---|
| таблицы и представления | `INFORMATION_SCHEMA.TABLES` |
| колонки, их типы, nullability, identity, комментарии | `INFORMATION_SCHEMA.COLUMNS` |
| первичные ключи | `INFORMATION_SCHEMA.TABLE_CONSTRAINTS` + `INFORMATION_SCHEMA.KEY_COLUMN_USAGE` |
| внешние ключи | `INFORMATION_SCHEMA.TABLE_CONSTRAINTS` + `INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS` + `INFORMATION_SCHEMA.KEY_COLUMN_USAGE` |
| подпрограммы и их параметры | `INFORMATION_SCHEMA.ROUTINES` + `INFORMATION_SCHEMA.PARAMETERS` |

Все семь запросов провайдера приняты эталонной H2 2.5 на JVM и возвращают то, что должны:
таблицы с комментариями, колонки с типами и размерами, `IS_IDENTITY = YES` у identity-колонки,
первичные ключи и ссылки (`Children.ParentId` → `Parents.Id`).

Порт читает каталог (коммит движка `17708ad`), и провайдер читает его тремя отдельными
вопросами, без `JOIN`: так каталог не зависит от того, какие формы соединений читает движок.
Схемные тесты зелёные, включая комментарии и внешние ключи. Пустой ответ провайдер не даёт —
пустая схема была бы утверждением о базе, а не о порте.

Тот же каталог нужен EF-провайдеру для скаффолдинга, поэтому его появление в порте закрывает
сразу два пробела.

## Открытые дефекты провайдера

| Что | Симптом | Где |
|---|---|---|
| анонимный объект с массивом | `db.Query(sql, new { ids = new[] {1,2,3} })` не добавляет параметр в команду (`Command.Parameters.Count == 0`), SQL остаётся с `$ids`, и движок отвечает «variables (@name) are not ported». Надо передавать `new DataParameter("ids", ...)` | механизм анонимок linq2db, не движок: см. `ForumReferenceFormTests` |

Остальное в провайдере работает: запрос, вставка, фильтр с параметром и порядок — все идут
через linq2db в движок и возвращают то, что положили.

## Что нашёл набор ModelTests и что в провайдере из-за этого исправлено

Набор `H2Sharp.Linq2Db.ModelTests` спрашивает у провайдера живую базу: модель форума,
наполнение, запросы, правку, типы, функции H2, сырые запросы. Он нашёл в провайдере дефекты,
которые набор провайдера не видит: тот проверяет форму SQL, а ModelTests спрашивает результат.

| Что | Было | Стало |
|---|---|---|
| nullability столбца | `"Id" integer not null  NOT NULL` — nullability писалась и в типе, и атрибутом | только атрибут: `"Id" integer NOT NULL` |
| длина текста | `"Text" varchar` — длина терялась | `"Text" varchar(50)` |
| точность числа | `"Money" numeric` — точность и разрядность терялись | `"Money" numeric(18, 2)` |
| тип момента времени | `DataType.DateTime2` (так linq2db держит `DateTime`) провайдеру был неизвестен, и столбец создавался как `varchar` | `timestamp` |
| тип последовательности байт | `byte[]` был зарегистрирован как массив байт: `"Bytes" smallint ARRAY` | `varbinary` — у H2 2.5 это `VARBINARY` |
| identity-столбец | в DDL identity не было, и вставка, отдающая ключ движку, не имела куда его положить | `GENERATED BY DEFAULT AS IDENTITY` — единственный автостолбец H2 2.5 |
| счётчик `LIMIT` | `LIMIT` без числа: в формате счётчика не было подстановки, и число терялось | `LIMIT 3` — число на месте |
| конкатенация | `a \|\| b` — трубы, которых у H2 2.5 нет вовсе: там трубы читает не порт, а эталон | `CONCAT(a, b)` — функция H2 2.5, и её читает и порт |
| место слова в тексте | `CHARINDEX(a, b)` — функция SQL Server | `LOCATE(a, b)` — функция H2 2.5, и эталон отвечает то же, что .NET |
| часть даты | члены даты не переводились вовсе | `EXTRACT(YEAR FROM x)` и `DATEADD(DAY, 1, x)` — формы H2 2.5 |
| флаг счётчика `LIMIT` | число `LIMIT` писалось литералом, потому что порт умел свернуть только литерал | флаг снят: число уходит параметром, и порт считает его в момент выполнения |
| член массива | `s.Forums.Contains(x)` не переводился вовсе: перевода членов для массивов не было | `ARRAY_CONTAINS(s.Forums, x)` — перевод в членов трансляторе; `Contains` over `MemoryExtensions` (куда C# биндит вызов по массиву) разворачивается через `op_Implicit` к колонке |
| день недели | `DayOfWeek` уходил в базовый перевод, который вычитает единицу после `EXTRACT(DOW)` (наследие PostgreSQL с воскресеньем-нолём), и вторник отвечал понедельником | `EXTRACT(DOW FROM x) % 7` напрямую из транслятора провайдера: ISO H2 (понедельник — один) в .NET (воскресенье — ноль), без двойного сдвига |
| битовые операции | `&`, `\|`, `^`, `<<`, `>>` писались инфиксами, которых у H2 нет: порт отвечал `ожидалось "statement"` | `BITAND`, `BITOR`, `BITXOR`, `LSHIFT`, `RSHIFT` — функции H2 2.5, по одной на тип операндов |
| построение даты | `new DateTime(y, m, d)` не переводился (у H2 нет `make_date`), а в проекции молча считался клиентом | `CAST(CONCAT(y, '-', m, '-', d) AS TIMESTAMP)` (и `AS DATE` для `DateOnly`): литерал читается так же; в предикате перевод обязателен |
| сравнение массивов целиком | `SequenceEqual` не переводился: `ReadOnlySpan` в дереве ронял построитель выражений | `array1 = array2` — H2 сравнивает массивы обычным `=`; перевод добавлен рядом с `Contains` |
| `TimeOnly` из `TIME` | чтение колонки `TIME` падало: движок отдаёт `TimeSpan`, а модель держит `TimeOnly`, и конверсии не было | `SetConvertExpression<TimeSpan, TimeOnly>` в схеме отображений |
| тип `BINARY` | `BINARY(10)` в каталоге не опознавался (`Undefined`), хотя H2 именно так его и пишет | `"BINARY" => DataType.Binary`; `MapSystemType` отдаёт `byte[]` через существующую ветку |
| лишний тип у функций массивов | generic-функции массивов (`ArrayContains<T>` и др.) писали третий аргумент с типом элемента | `IgnoreGenericParameters = true` в `H2FunctionAttribute`: H2 принимает только значения, а не типы |

Формы, которые провайдер пишет, сверены с эталоном: `EXTRACT(YEAR FROM …)`, `EXTRACT(DOW FROM …)`,
`EXTRACT(DOY FROM …)`, `EXTRACT(WEEK FROM …)`, `EXTRACT(QUARTER FROM …)`,
`EXTRACT(MILLISECOND FROM …)`, `DATEADD(DAY, 1, …)`, `DATEDIFF(DAY, a, b)`, `LOCATE`, `CONCAT`,
`SUBSTRING`, `CAST`, `COALESCE`, `CASE WHEN`, `LIMIT $p` — jar H2 2.5 на JVM принимает их все и
отвечает то, что отвечает .NET.

**Что из этого провайдер не смог.** День недели: H2 2.5 считает дни недели по ISO (понедельник —
один, воскресенье — семь), .NET считает наоборот (воскресенье — ноль). Провайдер переводит
`EXTRACT(DOW FROM x)` в остаток от деления на семь, и это даёт число .NET; эталон отвечает
`DOW` как ISO, и это проверено на jar.

## Формы типов: что провайдер пишет и почему именно так

Сверка с эталоном (`h2-2.5.259-SNAPSHOT.jar` на JVM) и с исходниками оригинала
(`../h2sharp/reference/h2/h2/src/main/org/h2/value/DataType.java`,
`command/Parser.java`) показала, что провайдер унаследовал от PostgreSQL не только форму, но и
названия вещей, которых в H2 2.5 нет.

| Что | Было (PostgreSQL) | Стало (H2 2.5) | Что говорит эталон |
|---|---|---|---|
| столбец `DateTimeOffset` | `varchar` | `timestamp with time zone` | `TIMESTAMP WITH TIME ZONE` — тип точки времени со смещением; `DateTimeOffset` у linq2db помечен `DataType.DateTimeOffset`, и без этого случая столбец создавался как `varchar` |
| тип массива | `integer[]` | `integer ARRAY` | `CREATE TABLE t (x integer[]);` → `Syntax error … expected ")"`; H2 пишет тип элементов и слово `ARRAY` после него |
| «массив держит элемент» | `array @> ARRAY[element]` | `ARRAY_CONTAINS(array, element)` | операторов-вместимости у H2 нет; `ARRAY_CONTAINS(ARRAY[1,NULL], NULL)` → TRUE, как и .NET-овский `Contains` |

**Массив и его имя.** У массива нет имени в схеме отображений linq2db: имя типа массива H2 —
это имя типа его элементов и слово `ARRAY` после него, и linq2db спрашивает имя типа у схемы
отображений, а не у провайдера. Схема отображений провайдера знает типы массивов
(`H2SharpMappingSchema` регистрирует `int[]`, `string[]` и другие с флагом `DataType.Array`),
так что имя называть руками больше не нужно; провайдер пишет `integer ARRAY` сам.

**Функции массива.** У H2 2.5 есть `ARRAY_APPEND`, `ARRAY_CAT`, `ARRAY_CONTAINS`,
`CARDINALITY` и `ARRAY_LENGTH` — провайдер отдаёт их как `H2SharpSpecificExtensions` с
пометкой `[H2Function]`, и имена в SQL те же, что у H2.

**Чего у H2 2.5 нет, и потому перевода нет:** место элемента в массиве
(`Function "ARRAY_POSITION" not found` — у H2 `ARRAY_CONTAINS` отвечает, есть ли элемент, а не
где он), пересечение двух массивов (`&&`) и один массив в другом (`<@`). Коррелированный
`UNNEST` в H2 2.5 невозможен: аргумент не может ссылаться на строку внешнего запроса, а
`LATERAL` в диалекте отсутствует. H2Sharp читает `LATERAL` как одобренное отклонение D-057, и
провайдер пишет `CROSS JOIN LATERAL` — поэтому `UNNEST(row.Array)` и табличные .NET-функции с
аргументом внешней строки работают на движке. Квантованное сравнение `x = ANY (arr)` у H2
есть, но провайдер его не пишет: `Contains` переводится в `ARRAY_CONTAINS`, а `SequenceEqual` —
в `=`, и у H2 нет нужды в квантованной форме там, где есть функция; голый `= ANY` движок
читает только в форме с подзапросом.

## Что сверено с эталоном

| Факт | Как проверено |
|---|---|
| H2 2.5 принимает и `FROM T a`, и `FROM T AS a` | jar на JVM: обе формы работают |
| грамматика пишет алиас как `[ [ AS ] newTableAlias ... ]` | `../h2sharp/docs/grammar.html` |
| у H2 2.5 нет `SCOPE_IDENTITY()`, `IDENTITY()`, `LAST_INSERT_ID()` | jar на JVM: все три «функция не найдена» |
| сгенерированный ключ приходит через ADO-канал generated keys | документация: «FINAL TABLE» и «retrieval of generated keys» |
| `DOUBLE` и `DOUBLE PRECISION` — один и тот же тип | порт: `"DOUBLE PRECISION", "DOUBLE", "FLOAT8"`; jar: оба принимаются |
| `VARCHAR`, `CHAR`, `NUMERIC`, `VARBINARY`, `UUID`, `JSON`, `CLOB`, `BLOB`, `TIMESTAMP`, `TIME`, `BOOLEAN`, `SMALLINT`, `INTEGER`, `BIGINT`, `REAL` принимаются | jar на JVM: все приняты |
| у H2 2.5 нет ни `CREATE COLLATION`, ни `COLLATE` у столбца, ни `COLLATE` в выражении | jar на JVM: `CREATE COLLATION` — ошибка, `COLLATE "x"` у столбца — ошибка; эталон читает `COLLATE` только в режиме совместимости, а коллация базы задаётся `SET COLLATION` и только именами из набора compare-mode |
| у H2 2.5 нет полнотекстового поиска: нет типа `tsvector`, нет `tsquery`, нет `to_tsvector` | jar на JVM: тип `tsvector` не найден, функция `to_tsvector` не найдена; индекса GIN/GIST у H2 2.5 нет вовсе |

Провайдер ничего из этого и не предлагает: коллации и полнотекстовый поиск в linq2db
не выражены, поэтому и снимать нечего. Провайдер EF Core (`dimzon/h2sharp-efcore`) эти
возможности из своего API убрал — там они были унаследованы от форка Npgsql, и H2 2.5 их
не имеет.

## Что из тестов PostgreSQL перенести нельзя

Тесты PostgreSQL переносятся в H2, но не все: часть из них проверяет то, чего в H2 2.5 нет и
не будет. Такие тесты выброшены, и это записано здесь, а не забыто.

| Тест | Почему не переносится |
|---|---|
| `TestJsonb` | у H2 2.5 нет типа `jsonb`, есть `json`; строковый JSON уже покрыт `H2SharpTypeTests` |
| `TestRange`, `TestRangeBulkCopy` | у H2 2.5 нет типов диапазонов (`int4range` и подобных) |
| `PartitionedTables` | в H2 2.5 нет партиционирования таблиц |
| `TestCustomType` | это PostgreSQL range-тип (`NpgsqlRange`), а не H2 ROW |
| `TestDynamicRecordFunction` | `jsonb_to_record` — функция PostgreSQL; H2 JSON не превращает документ в типизированную строку такой функцией |
| `BulkCopy*` | `BinaryCopy` — протокол PostgreSQL; у H2 2.5 нет ничего похожего, и в движке нет массовой загрузки |
| `PostgreSQLArrayTests`, `PostgreSQLExtensionsTests`, `Extensions/PostgreSQLTests*`, `Types/PostgreSQLTypeTests` | типы и расширения `Npgsql`: `NpgsqlPoint`, `NpgsqlInet`, `NpgsqlTypes`, `jsonb` — в H2 2.5 ничего подобного нет |

Шесть upstream-тестов вернулись в набор, потому что движок и провайдер их уже умеют:

* `TestBigInteger` — H2 2.5 хранит произвольную точность в `NUMERIC(78,0)`, а
  `H2DataReader.GetFieldValue<BigInteger>` отдаёт значение; `UIntXXMappingTest` — беззнаковые
  значения хранятся в более широких знаковых типах H2 (`integer`, `bigint`, `numeric(20,0)`).
  Оба перенесены в `H2SharpUpstreamTypeTests`; массовая загрузка из upstream-теста BigInteger
  не переносилась, потому что `BinaryCopy` — протокол PostgreSQL.
* `UnnestTest`/`UnnestTest2` — `UNNEST` по массиву каждой строки. Движок читает `LATERAL`
  (D-057), а провайдер пишет `CROSS JOIN LATERAL` для `CROSS APPLY`; тест
  `H2SharpUnnestTests` проверяет результат, а не только отсутствие исключения.
* `TestXml` — XML в H2 2.5 не является отдельным типом, но `XMLNODE`/`XMLTEXT` и
  зарегистрированная .NET-функция `XMLPARSE` дают текст, который linq2db читает в
  `XDocument` и `XmlDocument`; `H2SharpXmlTests`.
* `TestRecordTableFunction` — набор строк с двумя колонками, который H2Sharp отдаёт
  зарегистрированной табличной .NET-функцией; `H2SharpRecordTableFunctionTests`.
* `TestCustomAggregate` — вместо Java-класса H2Sharp регистрирует .NET-агрегат через
  `RegisterAggregate`; `H2SharpCustomAggregateTests` сравнивает его с встроенным `AVG`.

`H2SharpRowTypeTests` отдельно держит SQL `ROW`: H2 отдаёт его как набор полей.

А вот что переносится, то остаётся в наборе и теперь проходит: `COMMENT ON`, внешние ключи,
соединения, удвоенная кавычка в имени, большие объекты, `INTERVAL` в DDL и два параметра в
выражении. `CREATE ALIAS` остаётся отказом по D-037, а не дефектом порта.

## Набор ModelTests

`test/H2Sharp.Linq2Db.ModelTests` — набор о модели приложения: та же форумная модель, то же
наполнение, те же вопросы, что и в EF-наборе, но через API linq2db.

| Что в наборе | Файлы |
|---|---|
| модель форума и её таблицы | `Model/ForumModel.cs` |
| данные и их наполнение | `Seeding/ForumData.cs`, `Seeding/ForumSeeder.cs` |
| база теста: пустая и наполненная | `ForumDatabase.cs` |
| таблицы и строки | `ForumSeedTests.cs` |
| запросы по строкам | `ForumQueryTests.cs` |
| группировки и соединения | `ForumSetQueryTests.cs` |
| правка и удаление | `ForumUpdateTests.cs` |
| типы: то, что ушло, то и вернулось | `ForumTypeTests.cs` |
| функции H2 | `ForumFunctionTests.cs` |
| сырые запросы | `ForumSqlQueryTests.cs` |
| запросы без ожидания | `ForumAsyncTests.cs` |
| массивы: DDL, `ARRAY_CONTAINS`, `=`, `CARDINALITY` | `ForumArrayTests.cs` |
| оконные функции и агрегаты с `FILTER` | `ForumAggregateWindowTests.cs` |
| схема каталога: таблицы, типы, ключи | `ForumSchemaTests.cs` |
| типизированные колонки всех видов | `ForumTypedColumnTests.cs` |
| сам провайдер: функции, соединение, опции | `ForumProviderTests.cs` |
| формы, которые эталон принимает | `ForumReferenceFormTests.cs` |

Прогон:

| Прогон | Прошло | Упало | Всего |
|---|---:|---:|---:|
| `Category!=BlockedByPort` | 180 | 0 | 180 |
| `Category=BlockedByPort` | 0 | 0 | 0 |

Блок пуст: всё, что эталон принимает и что спрашивает набор, порт читает. `INTERSECT`,
`EXCEPT`, `WITHIN GROUP` в `LISTAGG` и `FILTER (WHERE ...)` у агрегата читаются с коммитом
движка `69d522a` («Port set operations, savepoints, ordered aggregates and scalar
subqueries») — тесты `The_authors_in_both_topics_are_met`,
`The_authors_in_only_one_topic_are_set_apart`,
`The_answers_of_one_topic_are_gathered_in_order`,
`The_hidden_answers_are_counted_with_a_filter` проходят. `= ANY` с параметром
работает при явном `DataParameter`; чтение `json` возвращает документ, потому что
провайдер передаёт JSON как `JsonDocument`.

Покрытие провайдера, измеренное этим набором: **1069 из 1227 строк (87,12 %)**. Порог держит
`tools/CheckCoverage.ps1`.

## Набор тестов linq2db

В исходниках linq2db есть набор на 3300 файлов, и он **устроен по провайдерам**: каждый
data-driven тест в атрибуте перечисляет провайдеров, для которых он идёт.

| | |
|---|---:|
| атрибутов `IncludeDataSources` с явным списком провайдеров | 3734 |
| атрибутов без списка (то есть «для любого провайдера») | **0** |
| различных констант `TestProvName.*` | 115 |

Провайдер-независимых тестов нет ни одного, поэтому «просто навести набор на H2Sharp» нельзя:
список провайдеров перечислен в каждом атрибуте.

Что сделано, чтобы набор стал наводим:

* провайдер **регистрируется сам** — `H2SharpProviderRegistration` добавляет его в список
  известных linq2db при загрузке сборки (`DataConnection.AddProviderDetector`). Поэтому имя
  «H2Sharp» работает и в строке подключения, и в конфигурации набора;
* набор linq2db собирается и запускается против H2Sharp: проект тестов ссылается на провайдер,
  в `UserDataProviders.json` описана строка подключения, запуск — `linq2db.Tests.exe
  --provider H2Sharp`;
* прогон без списка провайдеров в атрибутах даёт 834 зелёных теста — это тесты самого linq2db
  (генерация SQL, маппинг, выражения), базы они не касаются.

Чтобы пошли провайдерные тесты, нужно расширить константы `TestProvName` (один файл, 115
констант) именем «H2Sharp». Тогда исполнятся около 3700 тестов, и большинство из них упадёт:
они проверяют SQL PostgreSQL, а не H2, и требуют возможностей, которых у H2 2.5 нет
(`jsonb`, диапазоны, составные типы, `BinaryCopy`). Это был бы тот же список отличий H2 от
PostgreSQL, что и в EF-наборе, но полученный от независимого источника.
