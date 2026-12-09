// GENERATED from ui\pricing\fixtures\*.json (keep the two the same: ui\pricing\pr-selftest.js checks it).
namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The sanitized DeepCarve answers the pricing self-tests read (docs\Pricing-Docker-Plan.md E5): the shape per
    /// QuoteIntegration, values illustrative, read 2026-12-09. No customer, user or supplier names (the supplier is
    /// "Example Supplier"). The same JSON as ui\pricing\fixtures.
    /// </summary>
    internal static class PricingFixtures
    {
        internal const string ItemTypes = @"{
 ""_note"": ""Shape per QuoteIntegration; values illustrative; read 2026-12-09"",
 ""data"": [
  {
   ""item_type_id"": 1,
   ""name"": ""Backer"",
   ""code"": ""BACK"",
   ""scope"": ""private"",
   ""primary_axis"": ""top_bottom"",
   ""weight_formula"": []
  },
  {
   ""item_type_id"": 16,
   ""name"": ""Base"",
   ""code"": ""BASE"",
   ""scope"": ""private"",
   ""primary_axis"": ""top_bottom"",
   ""weight_formula"": []
  },
  {
   ""item_type_id"": 3,
   ""name"": ""Bench Top"",
   ""code"": ""BTOP"",
   ""scope"": ""private"",
   ""primary_axis"": ""top_bottom"",
   ""weight_formula"": []
  },
  {
   ""item_type_id"": 15,
   ""name"": ""Bevel"",
   ""code"": ""BEV"",
   ""scope"": ""private"",
   ""primary_axis"": ""top_bottom"",
   ""weight_formula"": [
    {
     ""type"": ""variable"",
     ""value"": ""length""
    },
    {
     ""type"": ""operator"",
     ""value"": ""×""
    },
    {
     ""type"": ""variable"",
     ""value"": ""width""
    },
    {
     ""type"": ""operator"",
     ""value"": ""×""
    },
    {
     ""type"": ""variable"",
     ""value"": ""height""
    },
    {
     ""type"": ""operator"",
     ""value"": ""÷""
    },
    {
     ""type"": ""number"",
     ""value"": ""1728""
    },
    {
     ""type"": ""operator"",
     ""value"": ""×""
    },
    {
     ""type"": ""number"",
     ""value"": ""200""
    },
    {
     ""type"": ""operator"",
     ""value"": ""×""
    },
    {
     ""type"": ""number"",
     ""value"": ""0.95""
    }
   ]
  },
  {
   ""item_type_id"": 7,
   ""name"": ""Flush"",
   ""code"": ""FL"",
   ""scope"": ""private"",
   ""primary_axis"": ""top_bottom"",
   ""weight_formula"": []
  },
  {
   ""item_type_id"": 12,
   ""name"": ""Pet Marker"",
   ""code"": ""PET"",
   ""scope"": ""global"",
   ""primary_axis"": ""top_bottom"",
   ""weight_formula"": []
  },
  {
   ""item_type_id"": 13,
   ""name"": ""Slant"",
   ""code"": ""SL"",
   ""scope"": ""private"",
   ""primary_axis"": ""front_back"",
   ""weight_formula"": []
  },
  {
   ""item_type_id"": 14,
   ""name"": ""Tablet"",
   ""code"": ""TAB"",
   ""scope"": ""private"",
   ""primary_axis"": ""front_back"",
   ""weight_formula"": []
  }
 ]
}";

        internal const string Stones = @"{
 ""_note"": ""Shape per QuoteIntegration; values illustrative; read 2026-12-09"",
 ""entries"": [
  {
   ""name"": ""Barre Grey"",
   ""code"": ""BG"",
   ""supplierId"": 5,
   ""supplierName"": ""Example Supplier"",
   ""isOwn"": false,
   ""itemTypes"": [
    {
     ""itemTypeId"": 16,
     ""stoneId"": 3002,
     ""legacyId"": null,
     ""bounds"": null,
     ""cells"": [
      {
       ""id"": 9001,
       ""bracketId"": 101,
       ""price"": 71
      },
      {
       ""id"": 9002,
       ""bracketId"": 102,
       ""price"": 85
      }
     ]
    }
   ]
  }
 ]
}";

        internal const string PriceMatrix = @"{
 ""_note"": ""Shape per QuoteIntegration; values illustrative; read 2026-12-09"",
 ""itemTypes"": [
  {
   ""id"": 16,
   ""name"": ""Base""
  },
  {
   ""id"": 15,
   ""name"": ""Bevel""
  }
 ],
 ""columns"": [
  {
   ""itemTypeId"": 16,
   ""itemTypeName"": ""Base"",
   ""bracketId"": 101,
   ""label"": ""4\"" Base"",
   ""key"": ""4inchprice""
  },
  {
   ""itemTypeId"": 16,
   ""itemTypeName"": ""Base"",
   ""bracketId"": 102,
   ""label"": ""6\"" Base"",
   ""key"": ""6inchprice""
  },
  {
   ""itemTypeId"": 15,
   ""itemTypeName"": ""Bevel"",
   ""bracketId"": 86,
   ""label"": ""8\"" Bevel"",
   ""key"": ""8inchprice""
  }
 ],
 ""entries"": [
  {
   ""colour"": ""Barre Grey"",
   ""code"": ""BG"",
   ""rows"": [
    {
     ""stoneId"": 3001,
     ""stoneIds"": [
      3001,
      3002
     ],
     ""supplierName"": ""Example Supplier"",
     ""isPreferred"": true,
     ""limitsByItemType"": {},
     ""prices"": {
      ""16:101"": 71,
      ""16:102"": 85,
      ""15:86"": 114
     }
    }
   ]
  }
 ]
}";

        internal const string FinishRates = @"{
 ""_note"": ""Shape per QuoteIntegration; values illustrative; read 2026-12-09"",
 ""entries"": [
  {
   ""id"": 501,
   ""name"": ""Straight Side"",
   ""finishNameId"": 77,
   ""finishTypes"": [
    {
     ""id"": 1,
     ""name"": ""Dusted""
    },
    {
     ""id"": 2,
     ""name"": ""Polish""
    },
    {
     ""id"": 3,
     ""name"": ""Rock Pitch""
    },
    {
     ""id"": 4,
     ""name"": ""Sawn""
    },
    {
     ""id"": 5,
     ""name"": ""Steeled""
    }
   ],
   ""rates"": [
    {
     ""id"": 7001,
     ""pricingType"": ""linear_foot"",
     ""minimumCharge"": null,
     ""itemType"": {
      ""id"": 14,
      ""bounds"": null,
      ""allowedSides"": [
       ""top"",
       ""left"",
       ""right""
      ],
      ""dimConfig"": null
     },
     ""cells"": [
      {
       ""id"": 1,
       ""bracketId"": null,
       ""finishTypeId"": 2,
       ""price"": 0
      }
     ]
    }
   ]
  },
  {
   ""id"": 502,
   ""name"": ""Straight Side"",
   ""finishNameId"": 77,
   ""finishTypes"": [
    {
     ""id"": 1,
     ""name"": ""Dusted""
    },
    {
     ""id"": 2,
     ""name"": ""Polish""
    },
    {
     ""id"": 3,
     ""name"": ""Rock Pitch""
    },
    {
     ""id"": 4,
     ""name"": ""Sawn""
    },
    {
     ""id"": 5,
     ""name"": ""Steeled""
    }
   ],
   ""rates"": [
    {
     ""id"": 7002,
     ""pricingType"": ""linear_foot"",
     ""minimumCharge"": null,
     ""itemType"": {
      ""id"": 16,
      ""bounds"": null,
      ""allowedSides"": [
       ""front"",
       ""back"",
       ""left"",
       ""right""
      ],
      ""dimConfig"": null
     },
     ""cells"": [
      {
       ""id"": 11,
       ""bracketId"": 101,
       ""finishTypeId"": 1,
       ""price"": 0
      },
      {
       ""id"": 12,
       ""bracketId"": 101,
       ""finishTypeId"": 2,
       ""price"": 31
      },
      {
       ""id"": 13,
       ""bracketId"": 101,
       ""finishTypeId"": 3,
       ""price"": 0
      },
      {
       ""id"": 14,
       ""bracketId"": 101,
       ""finishTypeId"": 4,
       ""price"": 14
      },
      {
       ""id"": 15,
       ""bracketId"": 101,
       ""finishTypeId"": 5,
       ""price"": 22
      },
      {
       ""id"": 16,
       ""bracketId"": 104,
       ""finishTypeId"": 2,
       ""price"": 38
      },
      {
       ""id"": 17,
       ""bracketId"": 104,
       ""finishTypeId"": 4,
       ""price"": 20
      },
      {
       ""id"": 18,
       ""bracketId"": 104,
       ""finishTypeId"": 5,
       ""price"": 29
      }
     ]
    }
   ]
  },
  {
   ""id"": 503,
   ""name"": ""2\"" Margins"",
   ""finishNameId"": 78,
   ""finishTypes"": [
    {
     ""id"": 2,
     ""name"": ""Polish""
    },
    {
     ""id"": 4,
     ""name"": ""Sawn""
    },
    {
     ""id"": 5,
     ""name"": ""Steeled""
    }
   ],
   ""rates"": [
    {
     ""id"": 7003,
     ""pricingType"": ""linear_foot"",
     ""minimumCharge"": null,
     ""itemType"": {
      ""id"": 16,
      ""bounds"": null,
      ""allowedSides"": [
       ""front"",
       ""back"",
       ""left"",
       ""right""
      ],
      ""dimConfig"": null
     },
     ""cells"": [
      {
       ""id"": 21,
       ""bracketId"": 101,
       ""finishTypeId"": 2,
       ""price"": 26
      },
      {
       ""id"": 22,
       ""bracketId"": 101,
       ""finishTypeId"": 4,
       ""price"": 16
      },
      {
       ""id"": 23,
       ""bracketId"": 101,
       ""finishTypeId"": 5,
       ""price"": 19
      }
     ]
    }
   ]
  },
  {
   ""id"": 504,
   ""name"": ""Face"",
   ""finishNameId"": 79,
   ""finishTypes"": [
    {
     ""id"": 2,
     ""name"": ""Polish""
    }
   ],
   ""rates"": [
    {
     ""id"": 7004,
     ""pricingType"": ""square_foot"",
     ""minimumCharge"": null,
     ""itemType"": {
      ""id"": 16,
      ""bounds"": null,
      ""allowedSides"": [
       ""top""
      ],
      ""dimConfig"": null
     },
     ""cells"": [
      {
       ""id"": 31,
       ""bracketId"": 101,
       ""finishTypeId"": 2,
       ""price"": 0
      }
     ]
    }
   ]
  }
 ]
}";

        internal const string Services = @"{
 ""_note"": ""Shape per QuoteIntegration; values illustrative; read 2026-12-09"",
 ""entries"": [
  {
   ""id"": 601,
   ""name"": ""Starburst"",
   ""serviceNameId"": 90,
   ""pricingType"": ""per_piece"",
   ""minimumCharge"": 350,
   ""itemType"": {
    ""id"": 16
   },
   ""cells"": [
    {
     ""id"": 41,
     ""bracketId"": null,
     ""price"": 350
    }
   ]
  },
  {
   ""id"": 602,
   ""name"": ""Additional Character"",
   ""serviceNameId"": 91,
   ""pricingType"": ""per_instance"",
   ""minimumCharge"": null,
   ""itemType"": {
    ""id"": 16
   },
   ""cells"": [
    {
     ""id"": 42,
     ""bracketId"": null,
     ""price"": 3
    }
   ]
  },
  {
   ""id"": 603,
   ""name"": ""Sandblast"",
   ""serviceNameId"": 92,
   ""pricingType"": ""square_foot"",
   ""minimumCharge"": null,
   ""itemType"": {
    ""id"": 16
   },
   ""cells"": [
    {
     ""id"": 43,
     ""bracketId"": 101,
     ""price"": 0
    }
   ]
  }
 ]
}";

        internal const string AdjustmentTypes = @"{
 ""_note"": ""Shape per QuoteIntegration; values illustrative; read 2026-12-09"",
 ""data"": [
  {
   ""id"": 1,
   ""name"": ""Discount"",
   ""category"": ""Discount"",
   ""effect"": ""subtract"",
   ""amount"": null
  },
  {
   ""id"": 2,
   ""name"": ""Extra Charge"",
   ""category"": ""Other"",
   ""effect"": ""add"",
   ""amount"": null
  },
  {
   ""id"": 3,
   ""name"": ""Gold Leaf - Emblem"",
   ""category"": ""Other"",
   ""effect"": ""add"",
   ""amount"": null
  },
  {
   ""id"": 4,
   ""name"": ""Remake Monument"",
   ""category"": ""Discount"",
   ""effect"": ""divide"",
   ""amount"": 1.4
  }
 ]
}";
    }
}
