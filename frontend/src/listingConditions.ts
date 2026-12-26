export const listingConditions = ['Like New', 'Excellent', 'Good', 'Fair', 'Poor'] as const

export function conditionLabel(value: string) {
  const normalized = value.trim().replace(/ condition$/i, '').toLowerCase()
  return listingConditions.find(condition => condition.toLowerCase() === normalized)
}
