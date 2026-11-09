using System;
using System.Collections;
using System.Reflection;

public static class UdpBooleanCalculationRegressionTest
{
    private const BindingFlags Methods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static Assembly addin;

    public static int Main(string[] args)
    {
        try
        {
            addin = Assembly.LoadFrom(args[0]);
            // The calculator only needs DTOs; a null SCAPI application avoids opening Erwin or creating COM objects.
            Type calculatorType = addin.GetType("VeloxapEDGErwinTools.AddIn.VeloxapEDGErwinLib", true);
            object calculator = calculatorType.GetConstructors(Methods)[0].Invoke(new object[] { null });
            string[] trueValues = { "True", "TRUE", "true", "tRuE" };
            string[] falseValues = { "False", "FALSE", "false", "fAlSe" };

            foreach (string value in trueValues)
            {
                CheckCalculation(calculator, value, "False", "False", 12);
                CheckCalculation(calculator, "False", value, "False", 12);
                CheckCalculation(calculator, "False", "False", value, 12);
                CheckCalculation(calculator, value, value, value, 48);
                CheckTableCalculation(value, 12);
            }
            foreach (string value in falseValues)
            {
                CheckCalculation(calculator, value, "False", "False", 6);
                CheckCalculation(calculator, "False", value, "False", 6);
                CheckCalculation(calculator, "False", "False", value, 6);
                CheckCalculation(calculator, value, value, value, 6);
                CheckTableCalculation(value, 6);
            }

            Console.WriteLine("PASS: personal, sensitive and secret flag casing; UDP security preview and calculation casing.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return 1;
        }
    }

    private static void CheckCalculation(object calculator, string personal, string sensitive, string secret, int expected)
    {
        object column = Create("ScapiColumnInfo");
        object property = Create("ScapiPropertyInfo");
        Set(property, "ClassName", "Attribute.Physical.Kisisel_Veri_Mi");
        Set(property, "Format", personal);
        Set(property, "Value", personal);
        ((IList)Get(column, "Properties")).Add(property);
        IList columns = List(column.GetType());
        columns.Add(column);

        int actual = (int)Invoke(calculator, "CalculateGuvenlikSinifiDegeri", 6, columns, sensitive, secret);
        Require(actual == expected, "Personal=" + personal + ", Sensitive=" + sensitive + ", Secret=" + secret +
            ": expected " + expected + ", got " + actual + ".");
    }

    private static void CheckTableCalculation(string personalValue, long expected)
    {
        object model = Create("ModelInfo");
        object table = Create("ModelObject");
        Invoke(table, "setModelObject", "table-1", "Entity", "CASE_TEST");
        IList tableProperties = (IList)Invoke(table, "getoObjectProperty");
        AddProperty(tableProperties, "Entity.Physical.Erisilebilirlik", "3");
        AddProperty(tableProperties, "Entity.Physical.Butunluk", "3");
        AddProperty(tableProperties, "Entity.Physical.Gizlilik_Seviyesi", "3");
        AddProperty(tableProperties, "Entity.Physical.Veri_Degeri", "3");
        AddProperty(tableProperties, "Entity.Physical.Is_Sureci_Seviyesi", "Process (2)");
        AddProperty(tableProperties, "Entity.Physical.Banka_Gorece_Degeri", "6");
        AddProperty(tableProperties, "Entity.Physical.Guvenlik_Sinifi_Degeri", "0");
        object column = Create("ModelObject");
        Invoke(column, "setModelObject", "column-1", "Attribute", "COLUMN_1");
        AddProperty((IList)Invoke(column, "getoObjectProperty"), "Attribute.Physical.Kisisel_Veri_Mi", personalValue);
        IList children = List(column.GetType());
        children.Add(column);
        Invoke(table, "setoModelObjects", children);
        IList tables = List(table.GetType());
        tables.Add(table);
        Invoke(model, "setoModelObject", tables);

        Type service = addin.GetType("Veloxap.AddIn.Erwin.Services.TableUdpSecurityService", true);
        object preview = service.GetMethod("PreviewCalculation", Methods).Invoke(null,
            new object[] { model, "table-1", "CASE_TEST", "guvenliksinifidegeri" });
        Require((string)Get(preview, "CalculatedValue") == expected.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "Security preview must calculate personal flag " + personalValue + " as " + expected + ".");
        IList calculations = (IList)service.GetMethod("BuildSecurityClassCalculations", Methods).Invoke(null,
            new object[] { model, null });
        Require(calculations.Count == 1 && (long)Get(calculations[0], "ResultValue") == expected,
            "Security calculation must calculate personal flag " + personalValue + " as " + expected + ".");
    }

    private static void AddProperty(IList properties, string name, string value)
    {
        object property = Create("ObjectProperty");
        Invoke(property, "setObjectProperty", "property-id", name, "String", value, value);
        properties.Add(property);
    }

    private static object Create(string name)
    {
        return Activator.CreateInstance(addin.GetType("Veloxap.AddIn.Erwin.Models." + name, true));
    }

    private static IList List(Type itemType)
    {
        return (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(itemType));
    }

    private static object Invoke(object target, string method, params object[] args)
    {
        return target.GetType().GetMethod(method, Methods).Invoke(target, args);
    }

    private static object Get(object target, string name)
    {
        return target.GetType().GetProperty(name, Methods).GetValue(target, null);
    }

    private static void Set(object target, string name, object value)
    {
        target.GetType().GetProperty(name, Methods).SetValue(target, value, null);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
