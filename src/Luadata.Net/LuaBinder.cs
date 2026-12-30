using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace Luadata.Net
{
    // 仅绑定解析器已经验证过的数据，类型信息全部来自调用方。
    internal static class LuaBinder
    {
        internal static T Bind<T>(object value) => (T)Bind(value, typeof(T), "$");

        private static object Bind(object value, Type target, string path)
        {
            if (target == typeof(object)) return value;

            Type underlying = Nullable.GetUnderlyingType(target);
            if (value == null)
            {
                if (!target.IsValueType || underlying != null) return null;
                throw new LuaDataBindingException(path, target, null);
            }

            Type type = underlying ?? target;
            if (value.GetType() == type) return value;
            if (value is long || value is double)
                return BindNumber(value, target, type, path);

            var list = value as List<object>;
            var fields = value as Dictionary<object, object>;
            if (list == null && fields == null)
                throw new LuaDataBindingException(path, target, value);

            Type definition = type.IsGenericType ? type.GetGenericTypeDefinition() : null;
            if (definition == typeof(Dictionary<,>))
                return BindDictionary(list, fields, type, path);

            if (list != null && (type.IsArray || definition == typeof(List<>)))
            {
                if (type.IsArray && type != type.GetElementType().MakeArrayType())
                    throw new LuaDataBindingException(path, target, value);

                Type itemType = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
                IList result = type.IsArray
                    ? (IList)Array.CreateInstance(itemType, list.Count)
                    : (IList)Activator.CreateInstance(type);
                for (int i = 0; i < list.Count; i++)
                {
                    object item = Bind(list[i], itemType, IndexPath(path, i));
                    if (type.IsArray) result[i] = item;
                    else result.Add(item);
                }
                return result;
            }

            if (type.IsClass && !type.IsAbstract && !typeof(IEnumerable).IsAssignableFrom(type)
                && type.GetConstructor(Type.EmptyTypes) != null)
            {
                if (list != null && list.Count != 0)
                    throw new LuaDataBindingException(IndexPath(path, 0), target, list[0],
                        "An object requires named fields.");
                return BindClass(type, value, path);
            }

            throw new LuaDataBindingException(path, target, value);
        }

        private static object BindNumber(object value, Type target, Type type, string path)
        {
            TypeCode code = Type.GetTypeCode(type);
            if (type.IsEnum || code < TypeCode.SByte || code > TypeCode.Double)
                throw new LuaDataBindingException(path, target, value);

            if (code <= TypeCode.UInt64 && value is double d && d != Math.Truncate(d))
                throw new LuaDataBindingException(path, target, value, "Expected a whole number.");

            try
            {
                object result = Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
                if (result is float f && float.IsInfinity(f)) throw new OverflowException();
                return result;
            }
            catch (OverflowException ex)
            {
                throw new LuaDataBindingException(path, target, value, "Number out of range.", ex);
            }
        }

        private static object BindDictionary(List<object> list, Dictionary<object, object> fields,
            Type type, string path)
        {
            var result = (IDictionary)Activator.CreateInstance(type);
            Type[] types = type.GetGenericArguments();
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                    Add(1L + i, list[i], IndexPath(path, i));
            }
            else
            {
                foreach (var pair in fields)
                    Add(pair.Key, pair.Value, FieldPath(path, pair.Key));
            }
            return result;

            void Add(object key, object item, string fieldPath)
            {
                object converted = Bind(key, types[0], fieldPath);
                if (result.Contains(converted))
                    throw new LuaDataBindingException(fieldPath, types[0], key,
                        "Distinct keys convert to the same dictionary key.");
                result.Add(converted, Bind(item, types[1], fieldPath));
            }
        }

        private static object BindClass(Type type, object value, string path)
        {
            object instance;
            try
            {
                instance = Activator.CreateInstance(type);
            }
            catch (TargetInvocationException ex)
            {
                throw new LuaDataBindingException(path, type, value,
                    "Constructor failed.", ex.InnerException);
            }

            // 空表被解析为列表，绑定到类时保留所有构造默认值。
            if (!(value is Dictionary<object, object> fields)) return instance;
            var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetSetMethod() != null && p.GetIndexParameters().Length == 0).ToArray();
            var assigned = new HashSet<PropertyInfo>();
            foreach (var field in fields)
            {
                string fieldPath = FieldPath(path, field.Key);
                if (!(field.Key is string name))
                    throw new LuaDataBindingException(fieldPath, type, field.Value, "Expected a named field.");

                // 派生类可能隐藏基类的同名属性，不能依赖反射枚举顺序。
                PropertyInfo exact = null;
                PropertyInfo fallback = null;
                bool ambiguous = false;
                foreach (var property in properties)
                {
                    if (property.Name == name)
                    {
                        if (exact != null)
                            throw new LuaDataBindingException(fieldPath, type, field.Value,
                                "Multiple properties have the same name.");
                        exact = property;
                    }
                    else if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        ambiguous = fallback != null;
                        fallback = property;
                    }
                }
                var match = exact ?? fallback;
                if (match == null) continue;
                if ((exact == null && ambiguous) || !assigned.Add(match))
                    throw new LuaDataBindingException(fieldPath, type, field.Value,
                        "Ambiguous or repeated property assignment.");

                object converted = Bind(field.Value, match.PropertyType, fieldPath);
                try
                {
                    match.SetValue(instance, converted);
                }
                catch (TargetInvocationException ex)
                {
                    throw new LuaDataBindingException(fieldPath, match.PropertyType, field.Value,
                        "Property setter failed.", ex.InnerException);
                }
            }
            return instance;
        }

        private static string IndexPath(string path, int index) =>
            path + "[" + (index + 1).ToString(CultureInfo.InvariantCulture) + "]";

        private static string FieldPath(string path, object key) =>
            key is string name && LuaSyntax.IsBareKey(name)
                ? path + "." + name
                : path + "[" + LuaData.Serialize(key) + "]";
    }
}
